using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Messenger.Core.Models
{
    public class Attachment
    {
        [Key]
        public Guid Id { get; set; }
        
        [Required]
        public Guid MessageId { get; set; }
        
        [Required]
        [MaxLength(255)]
        public string FileName { get; set; } = string.Empty;
        
        [Required]
        [MaxLength(500)]
        public string FileUrl { get; set; } = string.Empty;
        
        [Required]
        [MaxLength(100)]
        public string FileType { get; set; } = string.Empty;
        
        public long FileSize { get; set; }
        
        public byte[]? Thumbnail { get; set; }
        
        // Навигационные свойства
        [ForeignKey("MessageId")]
        public virtual Message? Message { get; set; }
    }
}