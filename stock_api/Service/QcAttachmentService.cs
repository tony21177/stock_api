using Microsoft.EntityFrameworkCore;
using stock_api.Models;
using stock_api.Service.ValueObject;

namespace stock_api.Service
{
    public class QcAttachmentService
    {
        private readonly StockDbContext _dbContext;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly ILogger<QcAttachmentService> _logger;

        public QcAttachmentService(StockDbContext dbContext, IWebHostEnvironment webHostEnvironment, ILogger<QcAttachmentService> logger)
        {
            _dbContext = dbContext;
            _webHostEnvironment = webHostEnvironment;
            _logger = logger;
        }

        /// <summary>
        /// 儲存上傳的附件(尚未綁定品質確效單，MainId 為 NULL)
        /// 實體檔名使用 AttId，避免同名檔案互相覆蓋
        /// </summary>
        public async Task<(List<QcValidationAttachment>, string?)> UploadAttachments(List<IFormFile> files, string compId, string creatorId, string creatorName)
        {
            string fileFolder = Path.Combine(_webHostEnvironment.ContentRootPath, "uploads", "qc_attachment", compId, DateTime.Now.ToString("yyyyMM"));
            Directory.CreateDirectory(fileFolder);

            var savedFilePaths = new List<string>();
            var attachments = new List<QcValidationAttachment>();
            try
            {
                foreach (var formFile in files)
                {
                    string attId = Guid.NewGuid().ToString();
                    string fileName = Path.GetFileName(formFile.FileName);
                    string filePath = Path.Combine(fileFolder, attId + Path.GetExtension(fileName));

                    using (var stream = File.Create(filePath))
                    {
                        savedFilePaths.Add(filePath);
                        await formFile.CopyToAsync(stream);
                    }

                    attachments.Add(new QcValidationAttachment
                    {
                        AttId = attId,
                        CompId = compId,
                        FileName = fileName,
                        FilePath = filePath,
                        FileType = formFile.ContentType,
                        FileSize = formFile.Length,
                        CreatorId = creatorId,
                        CreatorName = creatorName,
                    });
                }

                _dbContext.QcValidationAttachments.AddRange(attachments);
                await _dbContext.SaveChangesAsync();
                return (attachments, null);
            }
            catch (Exception ex)
            {
                _logger.LogError("[UploadAttachments]上傳附件失敗：{msg}", ex);
                savedFilePaths.ForEach(DeleteFileQuietly);
                return (new List<QcValidationAttachment>(), ex.Message);
            }
        }

        public QcValidationAttachment? GetAttachmentByAttId(string attId, string compId)
        {
            return _dbContext.QcValidationAttachments.Where(a => a.AttId == attId && a.CompId == compId).FirstOrDefault();
        }

        public List<QcValidationAttachment> GetAttachmentsByAttIdList(List<string> attIdList, string compId)
        {
            return _dbContext.QcValidationAttachments.Where(a => attIdList.Contains(a.AttId) && a.CompId == compId).ToList();
        }

        public List<QcValidationAttachment> GetAttachmentsByMainIdList(List<string> mainIdList)
        {
            return _dbContext.QcValidationAttachments.Where(a => a.MainId != null && mainIdList.Contains(a.MainId))
                .OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).ToList();
        }

        /// <summary>
        /// 刪除尚未綁定品質確效單的附件(資料與實體檔案)
        /// </summary>
        public bool DeleteUnboundAttachment(QcValidationAttachment attachment)
        {
            try
            {
                int affected = _dbContext.QcValidationAttachments.Where(a => a.Id == attachment.Id && a.MainId == null).ExecuteDelete();
                if (affected == 0)
                {
                    return false;
                }
                DeleteFileQuietly(attachment.FilePath);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError("[DeleteUnboundAttachment]刪除附件失敗：{msg}", ex);
                return false;
            }
        }

        /// <summary>
        /// 刪除附件實體檔案(資料列已由呼叫端在交易中移除)
        /// </summary>
        public void DeleteFiles(List<string> filePaths)
        {
            filePaths.ForEach(DeleteFileQuietly);
        }

        public static QcAttachmentVo ToVo(QcValidationAttachment attachment)
        {
            return new QcAttachmentVo
            {
                AttId = attachment.AttId,
                MainId = attachment.MainId,
                FileName = attachment.FileName,
                FileType = attachment.FileType,
                FileSize = attachment.FileSize,
                CreatorId = attachment.CreatorId,
                CreatorName = attachment.CreatorName,
                CreatedAt = attachment.CreatedAt,
            };
        }

        private void DeleteFileQuietly(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError("[DeleteFileQuietly]刪除檔案失敗 {path}：{msg}", filePath, ex);
            }
        }
    }
}
