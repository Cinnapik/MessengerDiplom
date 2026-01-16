using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Messenger.Core;
using Messenger.Core.Models;
using Messenger.Data.Repositories;
using Microsoft.AspNetCore.Authorization;
using ChatType = Messenger.Core.ChatType;
using MessageType = Messenger.Core.MessageType;
using UserStatus = Messenger.Core.UserStatus;
using GrpcChat = Messenger.Core.Chat;
using GrpcChatMember = Messenger.Core.ChatMember;

namespace Messenger.Server.Services
{
    [Authorize]
    public class ChatService : Core.ChatService.ChatServiceBase
    {
        private readonly IChatRepository _chatRepository;
        private readonly IMessageRepository _messageRepository;
        private readonly IUserRepository _userRepository;
        
        public ChatService(
            IChatRepository chatRepository,
            IMessageRepository messageRepository,
            IUserRepository userRepository)
        {
            _chatRepository = chatRepository;
            _messageRepository = messageRepository;
            _userRepository = userRepository;
        }
        
        public override async Task<GetChatsResponse> GetUserChats(EmptyRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            var chats = await _chatRepository.GetUserChatsAsync(userId);
            
            var response = new GetChatsResponse();
            response.Chats.AddRange(chats.Select(MapToChatProto));
            
            return response;
        }
        
        public override async Task<GrpcChat> CreateChat(CreateChatRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            
            Core.Models.Chat chat;
            if (request.Type == ChatType.Private && request.MemberIds.Count == 1)
            {
                var otherUserId = Guid.Parse(request.MemberIds[0]);
                chat = await _chatRepository.CreatePrivateChatAsync(userId, otherUserId);
            }
            else
            {
                var memberIds = request.MemberIds.Select(Guid.Parse).ToList();
                chat = await _chatRepository.CreateGroupChatAsync(
                    request.Name,
                    request.Description,
                    userId,
                    memberIds);
            }
            
            return MapToChatProto(chat);
        }
        
        public override async Task<ChatMessage> SendMessage(SendMessageRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            var chatId = Guid.Parse(request.ChatId);
            
            var isMember = await _chatRepository.IsMemberAsync(chatId, userId);
            if (!isMember)
            {
                throw new RpcException(new Status(StatusCode.PermissionDenied, "You are not a member of this chat"));
            }
            
            var message = new Core.Models.Message
            {
                ChatId = chatId,
                SenderId = userId,
                Content = request.Content,
                MessageType = (Core.Models.MessageType)request.MessageType,
                ReplyToMessageId = string.IsNullOrEmpty(request.ReplyToMessageId) 
                    ? (Guid?)null 
                    : Guid.Parse(request.ReplyToMessageId)
            };
            
            if (request.Attachments.Any())
            {
                foreach (var attachmentProto in request.Attachments)
                {
                    var attachment = new Core.Models.Attachment
                    {
                        Id = Guid.NewGuid(),
                        FileName = attachmentProto.FileName,
                        FileUrl = attachmentProto.FileUrl,
                        FileType = attachmentProto.FileType,
                        FileSize = attachmentProto.FileSize,
                        Thumbnail = attachmentProto.Thumbnail.ToByteArray()
                    };
                    message.Attachments.Add(attachment);
                }
            }
            
            var savedMessage = await _messageRepository.AddAsync(message);
            
            return MapToChatMessageProto(savedMessage);
        }
        
        public override async Task<GetMessagesResponse> GetMessages(GetMessagesRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            var chatId = Guid.Parse(request.ChatId);
            
            var isMember = await _chatRepository.IsMemberAsync(chatId, userId);
            if (!isMember)
            {
                throw new RpcException(new Status(StatusCode.PermissionDenied, "You are not a member of this chat"));
            }
            
            var page = request.Pagination?.PageNumber ?? 1;
            var pageSize = request.Pagination?.PageSize ?? 50;
            var before = request.Before != null ? request.Before.ToDateTime() : (DateTime?)null;
            
            var messages = await _messageRepository.GetChatMessagesAsync(chatId, page, pageSize, before);
            var totalCount = await _messageRepository.GetTotalCountAsync(chatId);
            
            var response = new GetMessagesResponse
            {
                Messages = { messages.Select(MapToChatMessageProto) },
                Pagination = new PaginationResponse
                {
                    TotalCount = totalCount,
                    TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize),
                    CurrentPage = page
                }
            };
            
            return response;
        }
        
        public override async Task<StatusResponse> MarkAsRead(MarkAsReadRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            var messageId = Guid.Parse(request.MessageId);
            var chatId = Guid.Parse(request.ChatId);
            
            var isMember = await _chatRepository.IsMemberAsync(chatId, userId);
            if (!isMember)
            {
                throw new RpcException(new Status(StatusCode.PermissionDenied, "You are not a member of this chat"));
            }
            
            await _messageRepository.MarkAsReadAsync(messageId, userId);
            
            return new StatusResponse
            {
                Success = true,
                Message = "Message marked as read"
            };
        }
        
        public override async Task<StatusResponse> DeleteMessage(DeleteMessageRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            var messageId = Guid.Parse(request.MessageId);
            
            var message = await _messageRepository.GetByIdAsync(messageId);
            if (message == null)
            {
                throw new RpcException(new Status(StatusCode.NotFound, "Message not found"));
            }
            
            if (message.SenderId != userId)
            {
                throw new RpcException(new Status(StatusCode.PermissionDenied, "You can only delete your own messages"));
            }
            
            await _messageRepository.DeleteAsync(messageId);
            
            return new StatusResponse
            {
                Success = true,
                Message = "Message deleted"
            };
        }
        
        public override async Task<StatusResponse> EditMessage(EditMessageRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            var messageId = Guid.Parse(request.MessageId);
            
            var message = await _messageRepository.GetByIdAsync(messageId);
            if (message == null)
            {
                throw new RpcException(new Status(StatusCode.NotFound, "Message not found"));
            }
            
            if (message.SenderId != userId)
            {
                throw new RpcException(new Status(StatusCode.PermissionDenied, "You can only edit your own messages"));
            }
            
            message.Content = request.NewContent;
            await _messageRepository.UpdateAsync(message);
            
            return new StatusResponse
            {
                Success = true,
                Message = "Message edited"
            };
        }
        
        private Guid GetUserId(ServerCallContext context)
        {
            var userIdClaim = context.GetHttpContext().User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userIdClaim))
            {
                throw new RpcException(new Status(StatusCode.Unauthenticated, "User not authenticated"));
            }
            
            return Guid.Parse(userIdClaim);
        }
        
        private GrpcChat MapToChatProto(Core.Models.Chat chat)
        {
            var chatProto = new GrpcChat
            {
                Id = chat.Id.ToString(),
                Name = chat.Name,
                Description = chat.Description ?? "",
                Type = (ChatType)chat.Type,
                AvatarUrl = chat.AvatarUrl ?? "",
                CreatedAt = ToTimestamp(chat.CreatedAt)
            };
            
            if (chat.UpdatedAt.HasValue)
            {
                chatProto.UpdatedAt = ToTimestamp(chat.UpdatedAt.Value);
            }
            
            foreach (var member in chat.Members)
            {
                chatProto.Members.Add(new GrpcChatMember
                {
                    UserId = member.UserId.ToString(),
                    Username = member.User?.Username ?? "",
                    FullName = member.User?.FullName ?? "",
                    AvatarUrl = member.User?.AvatarUrl ?? "",
                    Status = (UserStatus)member.User?.Status!,
                    Role = member.Role,
                    JoinedAt = ToTimestamp(member.JoinedAt)
                });
            }
            
            if (chat.LastMessage != null)
            {
                chatProto.LastMessage = MapToChatMessageProto(chat.LastMessage);
            }
            
            return chatProto;
        }
        
        private ChatMessage MapToChatMessageProto(Core.Models.Message message)
        {
            var messageProto = new ChatMessage
            {
                Id = message.Id.ToString(),
                ChatId = message.ChatId.ToString(),
                SenderId = message.SenderId.ToString(),
                SenderName = message.Sender?.FullName ?? "",
                Content = message.Content,
                MessageType = (MessageType)message.MessageType,
                SentAt = ToTimestamp(message.SentAt),
                IsEdited = message.IsEdited
            };
            
            if (message.EditedAt.HasValue)
            {
                messageProto.EditedAt = ToTimestamp(message.EditedAt.Value);
            }
            
            foreach (var attachment in message.Attachments)
            {
                messageProto.Attachments.Add(new Core.Attachment
                {
                    Id = attachment.Id.ToString(),
                    FileName = attachment.FileName,
                    FileUrl = attachment.FileUrl,
                    FileType = attachment.FileType,
                    FileSize = attachment.FileSize,
                    Thumbnail = attachment.Thumbnail != null ? Google.Protobuf.ByteString.CopyFrom(attachment.Thumbnail) : Google.Protobuf.ByteString.Empty
                });
            }
            
            foreach (var read in message.ReadBy)
            {
                messageProto.ReadBy.Add(read.UserId.ToString());
            }
            
            return messageProto;
        }
        
        private Timestamp ToTimestamp(DateTime dateTime)
        {
            return Timestamp.FromDateTime(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc));
        }
    }
}