namespace stock_api.Service.ValueObject
{
    public class QcAttachmentVo
    {
        public string AttId { get; set; } = null!;
        public string? MainId { get; set; }
        public string FileName { get; set; } = null!;
        public string? FileType { get; set; }
        public long FileSize { get; set; }
        public string? CreatorId { get; set; }
        public string? CreatorName { get; set; }
        public DateTime? CreatedAt { get; set; }
    }
}
