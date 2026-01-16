using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Messenger.Core.Models
{
    public class Chat
    {
        [Key]
        public Guid Id { get; set; }
        
        [Required]
        [MaxLength(100)]
        public string Name { get; set; }
        
        [MaxLength(500)]
        public string Description { get; set; }
        
        public ChatType Type { get; set; }
        
        [MaxLength(500)]
        public string AvatarUrl { get; set; }
        
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        
        public DateTime? UpdatedAt { get; set; }
        
        // Навигационные свойства
        public virtual ICollection<ChatMember> Members { get; set; } = new List<ChatMember>();
        public virtual ICollection<Message> Messages { get; set; } = new List<Message>();
        
        // Внешний ключ для последнего сообщения
        public Guid? LastMessageId { get; set; }
        
        [ForeignKey("LastMessageId")]
        public virtual Message LastMessage { get; set; }
    }
    
    public enum ChatType
    {
        Private = 0,
        Group = 1,
        Channel = 2,
        Department = 3
    }
}