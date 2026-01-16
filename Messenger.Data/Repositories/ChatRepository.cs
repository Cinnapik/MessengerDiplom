using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Messenger.Core.Models;

namespace Messenger.Data.Repositories
{
    public interface IChatRepository
    {
        Task<Chat?> GetByIdAsync(Guid id);
        Task<IEnumerable<Chat>> GetUserChatsAsync(Guid userId);
        Task<IEnumerable<Chat>> GetGroupChatsAsync();
        Task<Chat?> GetPrivateChatAsync(Guid user1Id, Guid user2Id);
        Task<Chat> CreatePrivateChatAsync(Guid user1Id, Guid user2Id);
        Task<Chat> CreateGroupChatAsync(string name, string description, Guid creatorId, IEnumerable<Guid> memberIds);
        Task AddMemberAsync(Guid chatId, Guid userId, string role = "member");
        Task RemoveMemberAsync(Guid chatId, Guid userId);
        Task UpdateAsync(Chat chat);
        Task DeleteAsync(Guid id);
        Task<bool> IsMemberAsync(Guid chatId, Guid userId);
        Task<int> GetUnreadCountAsync(Guid chatId, Guid userId);
    }
    
    public class ChatRepository : IChatRepository
    {
        private readonly ApplicationDbContext _context;
        
        public ChatRepository(ApplicationDbContext context)
        {
            _context = context;
        }
        
        public async Task<Chat?> GetByIdAsync(Guid id)
        {
            return await _context.Chats
                .Include(c => c.Members)
                    .ThenInclude(cm => cm.User)
                .Include(c => c.LastMessage)
                    .ThenInclude(m => m!.Sender)
                .FirstOrDefaultAsync(c => c.Id == id);
        }
        
        public async Task<IEnumerable<Chat>> GetUserChatsAsync(Guid userId)
        {
            return await _context.Chats
                .Include(c => c.Members)
                    .ThenInclude(cm => cm.User)
                .Include(c => c.LastMessage)
                    .ThenInclude(m => m!.Sender)
                .Where(c => c.Members.Any(m => m.UserId == userId))
                .OrderByDescending(c => c.LastMessage != null ? c.LastMessage.SentAt : c.CreatedAt)
                .ToListAsync();
        }
        
        public async Task<IEnumerable<Chat>> GetGroupChatsAsync()
        {
            return await _context.Chats
                .Where(c => c.Type == ChatType.Group || c.Type == ChatType.Department || c.Type == ChatType.Channel)
                .Include(c => c.Members)
                    .ThenInclude(cm => cm.User)
                .ToListAsync();
        }
        
        public async Task<Chat?> GetPrivateChatAsync(Guid user1Id, Guid user2Id)
        {
            return await _context.Chats
                .Include(c => c.Members)
                    .ThenInclude(cm => cm.User)
                .Where(c => c.Type == ChatType.Private)
                .Where(c => c.Members.Any(m => m.UserId == user1Id) && c.Members.Any(m => m.UserId == user2Id))
                .FirstOrDefaultAsync();
        }
        
        public async Task<Chat> CreatePrivateChatAsync(Guid user1Id, Guid user2Id)
        {
            var user1 = await _context.Users.FindAsync(user1Id);
            var user2 = await _context.Users.FindAsync(user2Id);
            
            if (user1 == null || user2 == null)
                throw new ArgumentException("One or both users not found");
            
            // Проверяем, существует ли уже приватный чат
            var existingChat = await GetPrivateChatAsync(user1Id, user2Id);
            if (existingChat != null)
                return existingChat;
            
            var chat = new Chat
            {
                Id = Guid.NewGuid(),
                Name = $"{user1.FirstName} & {user2.FirstName}",
                Type = ChatType.Private,
                CreatedAt = DateTime.UtcNow
            };
            
            _context.Chats.Add(chat);
            
            // Добавляем участников
            var member1 = new ChatMember
            {
                Id = Guid.NewGuid(),
                ChatId = chat.Id,
                UserId = user1Id,
                Role = "member",
                JoinedAt = DateTime.UtcNow
            };
            
            var member2 = new ChatMember
            {
                Id = Guid.NewGuid(),
                ChatId = chat.Id,
                UserId = user2Id,
                Role = "member",
                JoinedAt = DateTime.UtcNow
            };
            
            _context.ChatMembers.AddRange(member1, member2);
            await _context.SaveChangesAsync();
            
            return (await GetByIdAsync(chat.Id))!;
        }
        
        public async Task<Chat> CreateGroupChatAsync(string name, string description, Guid creatorId, IEnumerable<Guid> memberIds)
        {
            var chat = new Chat
            {
                Id = Guid.NewGuid(),
                Name = name,
                Description = description,
                Type = ChatType.Group,
                CreatedAt = DateTime.UtcNow
            };
            
            _context.Chats.Add(chat);
            
            // Добавляем создателя как администратора
            var creatorMember = new ChatMember
            {
                Id = Guid.NewGuid(),
                ChatId = chat.Id,
                UserId = creatorId,
                Role = "admin",
                JoinedAt = DateTime.UtcNow
            };
            
            _context.ChatMembers.Add(creatorMember);
            
            // Добавляем остальных участников
            foreach (var memberId in memberIds.Where(id => id != creatorId))
            {
                var member = new ChatMember
                {
                    Id = Guid.NewGuid(),
                    ChatId = chat.Id,
                    UserId = memberId,
                    Role = "member",
                    JoinedAt = DateTime.UtcNow
                };
                _context.ChatMembers.Add(member);
            }
            
            await _context.SaveChangesAsync();
            return (await GetByIdAsync(chat.Id))!;
        }
        
        public async Task AddMemberAsync(Guid chatId, Guid userId, string role = "member")
        {
            var existingMember = await _context.ChatMembers
                .FirstOrDefaultAsync(cm => cm.ChatId == chatId && cm.UserId == userId);
            
            if (existingMember != null)
                return;
            
            var member = new ChatMember
            {
                Id = Guid.NewGuid(),
                ChatId = chatId,
                UserId = userId,
                Role = role,
                JoinedAt = DateTime.UtcNow
            };
            
            _context.ChatMembers.Add(member);
            await _context.SaveChangesAsync();
        }
        
        public async Task RemoveMemberAsync(Guid chatId, Guid userId)
        {
            var member = await _context.ChatMembers
                .FirstOrDefaultAsync(cm => cm.ChatId == chatId && cm.UserId == userId);
            
            if (member != null)
            {
                _context.ChatMembers.Remove(member);
                await _context.SaveChangesAsync();
            }
        }
        
        public async Task UpdateAsync(Chat chat)
        {
            chat.UpdatedAt = DateTime.UtcNow;
            _context.Chats.Update(chat);
            await _context.SaveChangesAsync();
        }
        
        public async Task DeleteAsync(Guid id)
        {
            var chat = await GetByIdAsync(id);
            if (chat != null)
            {
                _context.Chats.Remove(chat);
                await _context.SaveChangesAsync();
            }
        }
        
        public async Task<bool> IsMemberAsync(Guid chatId, Guid userId)
        {
            return await _context.ChatMembers
                .AnyAsync(cm => cm.ChatId == chatId && cm.UserId == userId);
        }
        
        public async Task<int> GetUnreadCountAsync(Guid chatId, Guid userId)
        {
            var lastReadAt = await _context.ChatMembers
                .Where(cm => cm.ChatId == chatId && cm.UserId == userId)
                .Select(cm => cm.LastReadAt)
                .FirstOrDefaultAsync();
            
            if (!lastReadAt.HasValue)
                return await _context.Messages.CountAsync(m => m.ChatId == chatId);
            
            return await _context.Messages
                .CountAsync(m => m.ChatId == chatId && m.SentAt > lastReadAt.Value);
        }
    }
}