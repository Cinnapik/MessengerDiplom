using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Messenger.Core.Models;

namespace Messenger.Data.Repositories
{
    public interface IUserRepository
    {
        Task<User?> GetByIdAsync(Guid id);
        Task<User?> GetByUsernameAsync(string username);
        Task<User?> GetByEmailAsync(string email);
        Task<IEnumerable<User>> GetAllAsync();
        Task<IEnumerable<User>> SearchAsync(string query, int page = 1, int pageSize = 20);
        Task<IEnumerable<User>> GetByDepartmentAsync(string department);
        Task<User> AddAsync(User user);
        Task UpdateAsync(User user);
        Task DeleteAsync(Guid id);
        Task<bool> ExistsAsync(string username, string email);
        Task UpdateStatusAsync(Guid userId, UserStatus status);
        Task UpdateLastSeenAsync(Guid userId);
        Task<User?> GetByRefreshTokenAsync(string refreshToken);
    }
    
    public class UserRepository : IUserRepository
    {
        private readonly ApplicationDbContext _context;
        
        public UserRepository(ApplicationDbContext context)
        {
            _context = context;
        }
        
        public async Task<User?> GetByIdAsync(Guid id)
        {
            return await _context.Users
                .Include(u => u.ChatMembers)
                .FirstOrDefaultAsync(u => u.Id == id);
        }
        
        public async Task<User?> GetByUsernameAsync(string username)
        {
            return await _context.Users
                .FirstOrDefaultAsync(u => u.Username == username);
        }
        
        public async Task<User?> GetByEmailAsync(string email)
        {
            return await _context.Users
                .FirstOrDefaultAsync(u => u.Email == email);
        }
        
        public async Task<IEnumerable<User>> GetAllAsync()
        {
            return await _context.Users
                .OrderBy(u => u.LastName)
                .ThenBy(u => u.FirstName)
                .ToListAsync();
        }
        
        public async Task<IEnumerable<User>> SearchAsync(string query, int page = 1, int pageSize = 20)
        {
            query = query?.ToLower() ?? string.Empty;
            
            return await _context.Users
                .Where(u => 
                    u.Username.ToLower().Contains(query) ||
                    (u.FirstName != null && u.FirstName.ToLower().Contains(query)) ||
                    (u.LastName != null && u.LastName.ToLower().Contains(query)) ||
                    u.Email.ToLower().Contains(query) ||
                    (u.Department != null && u.Department.ToLower().Contains(query)) ||
                    (u.Position != null && u.Position.ToLower().Contains(query)))
                .OrderBy(u => u.LastName)
                .ThenBy(u => u.FirstName)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
        }
        
        public async Task<IEnumerable<User>> GetByDepartmentAsync(string department)
        {
            return await _context.Users
                .Where(u => u.Department == department)
                .OrderBy(u => u.LastName)
                .ThenBy(u => u.FirstName)
                .ToListAsync();
        }
        
        public async Task<User> AddAsync(User user)
        {
            user.Id = Guid.NewGuid();
            user.CreatedAt = DateTime.UtcNow;
            
            _context.Users.Add(user);
            await _context.SaveChangesAsync();
            
            return user;
        }
        
        public async Task UpdateAsync(User user)
        {
            user.UpdatedAt = DateTime.UtcNow;
            _context.Users.Update(user);
            await _context.SaveChangesAsync();
        }
        
        public async Task DeleteAsync(Guid id)
        {
            var user = await GetByIdAsync(id);
            if (user != null)
            {
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();
            }
        }
        
        public async Task<bool> ExistsAsync(string username, string email)
        {
            return await _context.Users
                .AnyAsync(u => u.Username == username || u.Email == email);
        }
        
        public async Task UpdateStatusAsync(Guid userId, UserStatus status)
        {
            var user = await GetByIdAsync(userId);
            if (user != null)
            {
                user.Status = status;
                user.LastSeen = DateTime.UtcNow;
                await UpdateAsync(user);
            }
        }
        
        public async Task UpdateLastSeenAsync(Guid userId)
        {
            var user = await GetByIdAsync(userId);
            if (user != null)
            {
                user.LastSeen = DateTime.UtcNow;
                await UpdateAsync(user);
            }
        }
        
        public async Task<User?> GetByRefreshTokenAsync(string refreshToken)
        {
            return await _context.Users
                .FirstOrDefaultAsync(u => u.RefreshToken == refreshToken);
        }
    }
}