namespace stock_api.Controllers.Request
{
    public class UploadQcAttachmentRequest
    {
        // multipart/form-data 欄位名稱 files，可重複多次以上傳多個檔案
        public List<IFormFile> Files { get; set; } = new();
    }
}
