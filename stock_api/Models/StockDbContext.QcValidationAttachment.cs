#nullable enable
using Microsoft.EntityFrameworkCore;

namespace stock_api.Models;

// qc_validation_attachment 尚未透過 EF Core Power Tools 重新產生 StockDbContext，先以 partial 補上。
// 之後若重新產生 StockDbContext 並勾選 qc_validation_attachment，請刪除此檔以免重複定義。
public partial class StockDbContext
{
    public virtual DbSet<QcValidationAttachment> QcValidationAttachments { get; set; }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<QcValidationAttachment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("qc_validation_attachment", tb => tb.HasComment("品質確效附件"));

            entity.Property(e => e.AttId).HasComment("附件ID");
            entity.Property(e => e.CompId).HasComment("所屬組織ID");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.CreatorId).HasComment("上傳者 member.UserId");
            entity.Property(e => e.CreatorName).HasComment("上傳者名稱");
            entity.Property(e => e.FileName).HasComment("原始檔名");
            entity.Property(e => e.FilePath).HasComment("實體檔案路徑");
            entity.Property(e => e.FileSize).HasComment("檔案大小(bytes)");
            entity.Property(e => e.FileType).HasComment("Content-Type");
            entity.Property(e => e.MainId).HasComment("qc_validation_main.MainId，NULL 表示尚未綁定");
            entity.Property(e => e.UpdatedAt)
                .ValueGeneratedOnAddOrUpdate()
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
        });
    }
}
