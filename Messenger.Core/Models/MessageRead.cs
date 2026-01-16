using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Messenger.Core.Models
{
    public class MessageRead
    {
        [Key]
        public Guid Id { get; set; }
        
        [Required]
        public Guid MessageId { get; set; }
        
        [Required]
        public Guid UserId { get; set; }
        
        public DateTime ReadAt { get; set; } = DateTime.UtcNow;
        
        // Навигационные свойства
        [ForeignKey("MessageId")]
        public virtual Message? Message { get; set; }
        
        [ForeignKey("UserId")]
        public virtual User? User { get; set; }
    }
}