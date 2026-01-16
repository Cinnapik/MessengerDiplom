using Microsoft.EntityFrameworkCore;
using Messenger.Core.Models;

namespace Messenger.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }
        
        public DbSet<User> Users { get; set; }
        public DbSet<Chat> Chats { get; set; }
        public DbSet<Message> Messages { get; set; }
        public DbSet<Attachment> Attachments { get; set; }
        public DbSet<ChatMember> ChatMembers { get; set; }
        public DbSet<MessageRead> MessageReads { get; set; }
        
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            
            // Настройка индексов
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Username)
                .IsUnique();
                
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();
                
            modelBuilder.Entity<ChatMember>()
                .HasIndex(cm => new { cm.ChatId, cm.UserId })
                .IsUnique();
                
            modelBuilder.Entity<MessageRead>()
                .HasIndex(mr => new { mr.MessageId, mr.UserId })
                .IsUnique();
                
            // Настройка отношений
            modelBuilder.Entity<Chat>()
                .HasOne(c => c.LastMessage)
                .WithOne()
                .HasForeignKey<Chat>(c => c.LastMessageId)
                .OnDelete(DeleteBehavior.SetNull);
                
            modelBuilder.Entity<Message>()
                .HasOne(m => m.ReplyToMessage)
                .WithMany()
                .HasForeignKey(m => m.ReplyToMessageId)
                .OnDelete(DeleteBehavior.Restrict);
                
            // Настройка каскадного удаления
            modelBuilder.Entity<Chat>()
                .HasMany(c => c.Messages)
                .WithOne(m => m.Chat)
                .HasForeignKey(m => m.ChatId)
                .OnDelete(DeleteBehavior.Cascade);
                
            modelBuilder.Entity<Message>()
                .HasMany(m => m.Attachments)
                .WithOne(a => a.Message)
                .HasForeignKey(a => a.MessageId)
                .OnDelete(DeleteBehavior.Cascade);
                
            modelBuilder.Entity<Message>()
                .HasMany(m => m.ReadBy)
                .WithOne(mr => mr.Message)
                .HasForeignKey(mr => mr.MessageId)
                .OnDelete(DeleteBehavior.Cascade);
                
            // Настройка значений по умолчанию
            modelBuilder.Entity<User>()
                .Property(u => u.Status)
                .HasDefaultValue(UserStatus.Offline);
                
            modelBuilder.Entity<Message>()
                .Property(m => m.MessageType)
                .HasDefaultValue(MessageType.Text);
                
            modelBuilder.Entity<ChatMember>()
                .Property(cm => cm.Role)
                .HasDefaultValue("member");
        }
    }
}