using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Messenger.Core.Models;

namespace Messenger.Data.Repositories
{
    public interface IMessageRepository
    {
        Task<Message?> GetByIdAsync(Guid id);
        Task<IEnumerable<Message>> GetChatMessagesAsync(Guid chatId, int page = 1, int pageSize = 50, DateTime? before = null);
        Task<Message> AddAsync(Message message);
        Task UpdateAsync(Message message);
        Task DeleteAsync(Guid id);
        Task MarkAsReadAsync(Guid messageId, Guid userId);
        Task<int> GetTotalCountAsync(Guid chatId);
        Task<IEnumerable<Message>> SearchInChatAsync(Guid chatId, string query);
    }
    
    public class MessageRepository : IMessageRepository
    {
        private readonly ApplicationDbContext _context;
        
        public MessageRepository(ApplicationDbContext context)
        {
            _context = context;
        }
        
        public async Task<Message?> GetByIdAsync(Guid id)
        {
            return await _context.Messages
                .Include(m => m.Sender)
                .Include(m => m.Attachments)
                .Include(m => m.ReplyToMessage)
                .Include(m => m.ReadBy)
                .FirstOrDefaultAsync(m => m.Id == id);
        }
        
        public async Task<IEnumerable<Message>> GetChatMessagesAsync(Guid chatId, int page = 1, int pageSize = 50, DateTime? before = null)
        {
            var query = _context.Messages
                .Where(m => m.ChatId == chatId)
                .Include(m => m.Sender)
                .Include(m => m.Attachments)
                .Include(m => m.ReplyToMessage)
                .OrderByDescending(m => m.SentAt);
            
            if (before.HasValue)
            {
                query = (IOrderedQueryable<Message>)query.Where(m => m.SentAt < before.Value);
            }
            
            return await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
        }
        
        public async Task<Message> AddAsync(Message message)
        {
            message.Id = Guid.NewGuid();
            message.SentAt = DateTime.UtcNow;
            
            _context.Messages.Add(message);
            
            var chat = await _context.Chats.FindAsync(message.ChatId);
            if (chat != null)
            {
                chat.LastMessageId = message.Id;
                chat.UpdatedAt = DateTime.UtcNow;
                _context.Chats.Update(chat);
            }
            
            await _context.SaveChangesAsync();
            
            return (await GetByIdAsync(message.Id))!;
        }
        
        public async Task UpdateAsync(Message message)
        {
            message.EditedAt = DateTime.UtcNow;
            _context.Messages.Update(message);
            await _context.SaveChangesAsync();
        }
        
        public async Task DeleteAsync(Guid id)
        {
            var message = await GetByIdAsync(id);
            if (message != null)
            {
                _context.Messages.Remove(message);
                
                var chat = await _context.Chats
                    .Include(c => c.Messages.OrderByDescending(m => m.SentAt).Take(1))
                    .FirstOrDefaultAsync(c => c.Id == message.ChatId);
                
                if (chat != null && chat.LastMessageId == id)
                {
                    chat.LastMessageId = chat.Messages.FirstOrDefault()?.Id;
                    _context.Chats.Update(chat);
                }
                
                await _context.SaveChangesAsync();
            }
        }
        
        public async Task MarkAsReadAsync(Guid messageId, Guid userId)
        {
            var existingRead = await _context.MessageReads
                .FirstOrDefaultAsync(mr => mr.MessageId == messageId && mr.UserId == userId);
            
            if (existingRead != null)
                return;
            
            var messageRead = new MessageRead
            {
                Id = Guid.NewGuid(),
                MessageId = messageId,
                UserId = userId,
                ReadAt = DateTime.UtcNow
            };
            
            _context.MessageReads.Add(messageRead);
            
            var message = await _context.Messages.FindAsync(messageId);
            if (message != null)
            {
                var chatMember = await _context.ChatMembers
                    .FirstOrDefaultAsync(cm => cm.ChatId == message.ChatId && cm.UserId == userId);
                
                if (chatMember != null)
                {
                    chatMember.LastReadAt = DateTime.UtcNow;
                    _context.ChatMembers.Update(chatMember);
                }
            }
            
            await _context.SaveChangesAsync();
        }
        
        public async Task<int> GetTotalCountAsync(Guid chatId)
        {
            return await _context.Messages
                .CountAsync(m => m.ChatId == chatId);
        }
        
        public async Task<IEnumerable<Message>> SearchInChatAsync(Guid chatId, string query)
        {
            query = query?.ToLower() ?? string.Empty;
            
            return await _context.Messages
                .Where(m => m.ChatId == chatId && m.Content.ToLower().Contains(query))
                .Include(m => m.Sender)
                .OrderByDescending(m => m.SentAt)
                .Take(100)
                .ToListAsync();
        }
    }
}