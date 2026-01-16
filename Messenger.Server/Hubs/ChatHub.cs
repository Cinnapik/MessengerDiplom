using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Messenger.Core.Models;
using Messenger.Data.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace Messenger.Server.Hubs
{
    [Authorize]
    public class ChatHub : Hub
    {
        private readonly ILogger<ChatHub> _logger;
        private readonly IServiceProvider _serviceProvider;
        
        // Словарь для отслеживания подключений (UserId -> ConnectionId)
        private static readonly Dictionary<Guid, string> _userConnections = new();
        
        public ChatHub(
            ILogger<ChatHub> logger,
            IServiceProvider serviceProvider)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
        }
        
        public override async Task OnConnectedAsync()
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            var chatRepository = scope.ServiceProvider.GetRequiredService<IChatRepository>();
            
            var userId = GetUserId();
            var connectionId = Context.ConnectionId;
            
            lock (_userConnections)
            {
                _userConnections[userId] = connectionId;
            }
            
            // Обновляем статус пользователя на "Online"
            await userRepository.UpdateStatusAsync(userId, UserStatus.Online);
            
            // Уведомляем всех, что пользователь онлайн
            await Clients.AllExcept(connectionId).SendAsync("UserStatusChanged", userId, UserStatus.Online);
            
            // Добавляем пользователя в группы его чатов
            var userChats = await chatRepository.GetUserChatsAsync(userId);
            foreach (var chat in userChats)
            {
                await Groups.AddToGroupAsync(connectionId, chat.Id.ToString());
            }
            
            _logger.LogInformation("User {UserId} connected with connection ID {ConnectionId}", userId, connectionId);
            await base.OnConnectedAsync();
        }
        
        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            
            var userId = GetUserId();
            var connectionId = Context.ConnectionId;
            
            lock (_userConnections)
            {
                _userConnections.Remove(userId);
            }
            
            // Обновляем статус пользователя на "Offline" и время последнего посещения
            await userRepository.UpdateStatusAsync(userId, UserStatus.Offline);
            await userRepository.UpdateLastSeenAsync(userId);
            
            // Уведомляем всех, что пользователь оффлайн
            await Clients.AllExcept(connectionId).SendAsync("UserStatusChanged", userId, UserStatus.Offline);
            
            _logger.LogInformation("User {UserId} disconnected", userId);
            await base.OnDisconnectedAsync(exception);
        }
        
        public async Task SendMessage(string chatId, string content)
        {
            using var scope = _serviceProvider.CreateScope();
            var chatRepository = scope.ServiceProvider.GetRequiredService<IChatRepository>();
            var messageRepository = scope.ServiceProvider.GetRequiredService<IMessageRepository>();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            
            var userId = GetUserId();
            
            var isMember = await chatRepository.IsMemberAsync(Guid.Parse(chatId), userId);
            if (!isMember)
            {
                throw new HubException("You are not a member of this chat");
            }
            
            var message = new Message
            {
                ChatId = Guid.Parse(chatId),
                SenderId = userId,
                Content = content,
                MessageType = MessageType.Text,
                SentAt = DateTime.UtcNow
            };
            
            var savedMessage = await messageRepository.AddAsync(message);
            
            var messageDto = new
            {
                savedMessage.Id,
                savedMessage.ChatId,
                savedMessage.SenderId,
                SenderName = $"{savedMessage.Sender?.FirstName} {savedMessage.Sender?.LastName}",
                savedMessage.Content,
                savedMessage.MessageType,
                savedMessage.SentAt,
                IsEdited = savedMessage.IsEdited
            };
            
            await Clients.Group(chatId).SendAsync("ReceiveMessage", messageDto);
            
            await NotifyUsersAboutNewMessage(Guid.Parse(chatId), savedMessage, chatRepository);
        }
        
        public async Task MarkAsRead(string messageId, string chatId)
        {
            using var scope = _serviceProvider.CreateScope();
            var messageRepository = scope.ServiceProvider.GetRequiredService<IMessageRepository>();
            var chatRepository = scope.ServiceProvider.GetRequiredService<IChatRepository>();
            
            var userId = GetUserId();
            
            await messageRepository.MarkAsReadAsync(Guid.Parse(messageId), userId);
            
            await Clients.Group(chatId).SendAsync("MessageRead", messageId, userId, DateTime.UtcNow);
        }
        
        public async Task JoinChat(string chatId)
        {
            using var scope = _serviceProvider.CreateScope();
            var chatRepository = scope.ServiceProvider.GetRequiredService<IChatRepository>();
            
            var userId = GetUserId();
            
            var isMember = await chatRepository.IsMemberAsync(Guid.Parse(chatId), userId);
            if (!isMember)
            {
                throw new HubException("You are not a member of this chat");
            }
            
            await Groups.AddToGroupAsync(Context.ConnectionId, chatId);
            
            _logger.LogInformation("User {UserId} joined chat {ChatId}", userId, chatId);
        }
        
        public async Task LeaveChat(string chatId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, chatId);
            
            var userId = GetUserId();
            _logger.LogInformation("User {UserId} left chat {ChatId}", userId, chatId);
        }
        
        public async Task ChangeStatus(int status)
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            
            var userId = GetUserId();
            await userRepository.UpdateStatusAsync(userId, (UserStatus)status);
            
            await Clients.All.SendAsync("UserStatusChanged", userId, status);
        }
        
        private Guid GetUserId()
        {
            var userIdClaim = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userIdClaim))
            {
                throw new HubException("User not authenticated");
            }
            
            return Guid.Parse(userIdClaim);
        }
        
        private async Task NotifyUsersAboutNewMessage(Guid chatId, Message message, IChatRepository chatRepository)
        {
            var chat = await chatRepository.GetByIdAsync(chatId);
            if (chat == null) return;
            
            foreach (var member in chat.Members)
            {
                if (member.UserId == message.SenderId) continue;
                
                lock (_userConnections)
                {
                    if (_userConnections.TryGetValue(member.UserId, out var connectionId))
                    {
                        Clients.Client(connectionId).SendAsync("NewMessageNotification", new
                        {
                            ChatId = chatId,
                            ChatName = chat.Name,
                            Message = message.Content,
                            SenderName = $"{message.Sender?.FirstName} {message.Sender?.LastName}",
                            SentAt = message.SentAt
                        });
                    }
                }
            }
        }
        
        public async Task<IEnumerable<Guid>> GetOnlineUsersInChat(string chatId)
        {
            using var scope = _serviceProvider.CreateScope();
            var chatRepository = scope.ServiceProvider.GetRequiredService<IChatRepository>();
            
            var chat = await chatRepository.GetByIdAsync(Guid.Parse(chatId));
            if (chat == null)
            {
                return Enumerable.Empty<Guid>();
            }
            
            var onlineUsers = new List<Guid>();
            lock (_userConnections)
            {
                foreach (var member in chat.Members)
                {
                    if (_userConnections.ContainsKey(member.UserId))
                    {
                        onlineUsers.Add(member.UserId);
                    }
                }
            }
            
            return onlineUsers;
        }
    }
}