using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Messenger.Core.Models
{
    public class Message
    {
        [Key]
        public Guid Id { get; set; }
        
        [Required]
        public Guid ChatId { get; set; }
        
        [Required]
        public Guid SenderId { get; set; }
        
        [Required]
        public string Content { get; set; }
        
        public MessageType MessageType { get; set; } = MessageType.Text;
        
        public DateTime SentAt { get; set; } = DateTime.UtcNow;
        
        public DateTime? EditedAt { get; set; }
        
        public bool IsEdited => EditedAt.HasValue;
        
        public Guid? ReplyToMessageId { get; set; }
        
        // Навигационные свойства
        [ForeignKey("ChatId")]
        public virtual Chat Chat { get; set; }
        
        [ForeignKey("SenderId")]
        public virtual User Sender { get; set; }
        
        [ForeignKey("ReplyToMessageId")]
        public virtual Message ReplyToMessage { get; set; }
        
        public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();
        public virtual ICollection<MessageRead> ReadBy { get; set; } = new List<MessageRead>();
    }
    
    public enum MessageType
    {
        Text = 0,
        File = 1,
        Image = 2,
        Video = 3,
        Audio = 4,
        System = 5
    }
}