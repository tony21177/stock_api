-- ============================================================
-- qc_validation_attachment: 新批號驗收紀錄表(品質確效)附件，一張單可有多個附件
--   MainId 為 NULL 表示已上傳但尚未隨品質確效單送出綁定
-- ============================================================
CREATE TABLE `qc_validation_attachment` (
  `id` int NOT NULL AUTO_INCREMENT,
  `AttId` varchar(100) NOT NULL COMMENT '附件ID',
  `MainId` varchar(100) DEFAULT NULL COMMENT 'qc_validation_main.MainId，NULL 表示尚未綁定',
  `CompId` varchar(45) NOT NULL COMMENT '所屬組織ID',
  `FileName` varchar(255) NOT NULL COMMENT '原始檔名',
  `FilePath` varchar(500) NOT NULL COMMENT '實體檔案路徑',
  `FileType` varchar(255) DEFAULT NULL COMMENT 'Content-Type',
  `FileSize` bigint NOT NULL DEFAULT '0' COMMENT '檔案大小(bytes)',
  `CreatorId` varchar(100) DEFAULT NULL COMMENT '上傳者 member.UserId',
  `CreatorName` varchar(100) DEFAULT NULL COMMENT '上傳者名稱',
  `CreatedAt` timestamp NULL DEFAULT CURRENT_TIMESTAMP,
  `UpdatedAt` timestamp NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`id`),
  UNIQUE KEY `AttId_UNIQUE` (`AttId`),
  KEY `idx_MainId` (`MainId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci COMMENT='品質確效附件';
