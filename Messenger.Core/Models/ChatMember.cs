using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Messenger.Core.Models
{
    public class ChatMember
    {
        [Key]
        public Guid Id { get; set; }
        
        [Required]
        public Guid ChatId { get; set; }
        
        [Required]
        public Guid UserId { get; set; }
        
        [MaxLength(50)]
        public string Role { get; set; } = "member";
        
        public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
        
        public DateTime? LastReadAt { get; set; }
        
        public bool IsMuted { get; set; }
        
        public bool IsPinned { get; set; }
        
        // Навигационные свойства
        [ForeignKey("ChatId")]
        public virtual Chat? Chat { get; set; }
        
        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }
}