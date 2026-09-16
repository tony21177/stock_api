-- =====================================================================
-- 部分取消某批次的採購入庫數量（例：入庫 14 組，實際只到 2 組，取消 12 組）
--
-- 使用方式：
--   1. 填入 @batch、@cancelQty（CompId 由入庫紀錄帶出，LotNumberBatch 全表唯一）
--   2. 執行「1. 事前檢查」，確認 ok = 1 且各數量正確
--   3. 執行「2. 取消部分入庫」與「3. 確認結果」
--   4. 結果正確就 COMMIT，否則 ROLLBACK
--
-- 注意：
--   - 條件不符時 @ok = 0，所有 UPDATE 都不會動到資料
--   - 取消數量不可超過此批剩餘可用量（已出庫、盤虧、退貨的部分不能取消）
--   - 要整批取消（取消後數量為 0）請改用「取消入庫批次.sql」
--   - 取消後驗收品項會變成部分入庫，剩下的數量之後可以再驗收入庫（會產生新批次 -2、-3）
--   - Workbench 出現 Error 1175 時，先執行 SET SQL_SAFE_UPDATES = 0;
-- =====================================================================

-- ========== 參數 ==========
SET @batch     = '請填LotNumberBatch';
SET @cancelQty = 12;

-- 先清空變數（查不到資料時 SELECT ... INTO 不會覆蓋舊值）
SET @compId = NULL, @inStockId = NULL, @itemId = NULL, @productId = NULL, @inQty = NULL, @remainQty = NULL,
    @createdAt = NULL, @acceptQty = NULL, @orderQty = NULL, @mainId = NULL, @productQty = NULL;


-- ========== 1. 事前檢查 ==========
SELECT CompId, InStockId, ItemId, ProductId, InStockQuantity,
       InStockQuantity + AdjustInQuantity - OutStockQuantity - AdjustOutQuantity - RejectQuantity,
       CreatedAt
  INTO @compId, @inStockId, @itemId, @productId, @inQty, @remainQty, @createdAt
FROM in_stock_item_record
WHERE LotNumberBatch = @batch;

SELECT AcceptQuantity, OrderQuantity, PurchaseMainId
  INTO @acceptQty, @orderQty, @mainId
FROM acceptance_item
WHERE ItemId = @itemId AND CompId = @compId
LIMIT 1;

SELECT InStockQuantity INTO @productQty
FROM warehouse_product
WHERE CompId = @compId AND ProductId = @productId;

SET @newInQty     = @inQty - @cancelQty;
SET @newAcceptQty = @acceptQty - @cancelQty;
SET @newStatus = CASE WHEN @newAcceptQty >= @orderQty THEN 'DONE'
                      WHEN @newAcceptQty > 0          THEN 'PART'
                      ELSE 'NONE' END;

SET @ok = IF(@inStockId IS NOT NULL             -- 找得到此批次
         AND @itemId IS NOT NULL                -- 採購入庫才可取消
         AND @acceptQty IS NOT NULL             -- 找得到驗收品項
         AND @cancelQty > 0
         AND @newInQty > 0                      -- 取消後還有數量（整批取消請用另一支）
         AND @remainQty >= @cancelQty           -- 取消的數量還在庫裡，沒被出庫、盤虧、退貨用掉
         AND @newAcceptQty >= 0                 -- 驗收數量不會變負數
         AND @productQty >= @cancelQty,         -- 品項庫存不會變負數
         1, 0);

SELECT @ok AS ok, @compId AS compId, @inStockId AS inStockId, @itemId AS itemId, @productId AS productId, @mainId AS purchaseMainId,
       @cancelQty AS cancelQty,
       @inQty AS inStockQty, @newInQty AS newInStockQty, @remainQty AS remainQty,
       @acceptQty AS acceptQty, @newAcceptQty AS newAcceptQty, @orderQty AS orderQty, @newStatus AS newStatus,
       @productQty AS productQty, @productQty - @cancelQty AS newProductQty;


-- ========== 2. 取消部分入庫 ==========
START TRANSACTION;

-- 2-1 扣回品項庫存
UPDATE warehouse_product
SET InStockQuantity = InStockQuantity - @cancelQty
WHERE CompId = @compId AND ProductId = @productId AND @ok = 1;

-- 2-2 入庫紀錄：扣入庫數量、入庫後數量，並重算出庫狀態
--     （MySQL 由左到右套用，OutStockStatus 取到的是已扣完的 InStockQuantity）
UPDATE in_stock_item_record
SET InStockQuantity = InStockQuantity - @cancelQty,
    AfterQuantity   = AfterQuantity - @cancelQty,
    OutStockStatus  = CASE
        WHEN OutStockQuantity + AdjustOutQuantity + RejectQuantity >= InStockQuantity + AdjustInQuantity THEN 'ALL'
        WHEN OutStockQuantity + AdjustOutQuantity + RejectQuantity > 0                                    THEN 'PART'
        ELSE 'NONE' END
WHERE InStockId = @inStockId AND @ok = 1;

-- 2-3 暫存入庫紀錄
UPDATE temp_in_stock_item_record
SET InStockQuantity = InStockQuantity - @cancelQty
WHERE LotNumberBatch = @batch AND CompId = @compId AND @ok = 1;

-- 2-4 採購子項（ReceiveQuantity 取到的是已扣完的 InStockQuantity）
UPDATE purchase_sub_item
SET InStockQuantity = InStockQuantity - @cancelQty,
    ReceiveQuantity = InStockQuantity,
    ReceiveStatus   = @newStatus
WHERE ItemId = @itemId AND @ok = 1;

-- 2-5 驗收品項
UPDATE acceptance_item
SET AcceptQuantity = @newAcceptQty,
    InStockStatus  = @newStatus
WHERE ItemId = @itemId AND CompId = @compId AND @ok = 1;

-- 2-6 重新計算採購主單驗收狀態（只處理 ALL_ACCEPT / PART_ACCEPT，CLOSE 的主單不動）
SELECT COUNT(*),
       COALESCE(SUM(InStockStatus IN ('DONE', 'CLOSE')), 0),
       COALESCE(SUM(AcceptQuantity > 0), 0)
  INTO @allCnt, @doneCnt, @acceptedCnt
FROM acceptance_item
WHERE PurchaseMainId = @mainId AND CompId = @compId;

UPDATE purchase_main_sheet
SET ReceiveStatus = CASE
        WHEN @doneCnt = @allCnt                       THEN 'ALL_ACCEPT'
        WHEN @acceptedCnt > 0                         THEN 'PART_ACCEPT'
        WHEN OwnerProcess IN ('AGREE', 'PART_AGREE')  THEN 'DELIVERED'
        ELSE 'NONE' END
WHERE PurchaseMainId = @mainId
  AND ReceiveStatus IN ('ALL_ACCEPT', 'PART_ACCEPT')
  AND @ok = 1;

-- 2-7（選用，預設不執行）修正此批之後各筆紀錄的庫存流水 OriginalQuantity / AfterQuantity
-- UPDATE in_stock_item_record SET OriginalQuantity = OriginalQuantity - @cancelQty, AfterQuantity = AfterQuantity - @cancelQty
-- WHERE CompId = @compId AND ProductId = @productId AND CreatedAt > @createdAt AND @ok = 1;
-- UPDATE out_stock_record SET OriginalQuantity = OriginalQuantity - @cancelQty, AfterQuantity = AfterQuantity - @cancelQty
-- WHERE CompId = @compId AND ProductId = @productId AND CreatedAt > @createdAt AND @ok = 1;


-- ========== 3. 確認結果 ==========
SELECT * FROM warehouse_product         WHERE CompId = @compId AND ProductId = @productId;
SELECT * FROM in_stock_item_record      WHERE InStockId = @inStockId;
SELECT * FROM temp_in_stock_item_record WHERE LotNumberBatch = @batch AND CompId = @compId;
SELECT * FROM purchase_sub_item         WHERE ItemId = @itemId;
SELECT * FROM acceptance_item           WHERE ItemId = @itemId;
SELECT * FROM purchase_main_sheet       WHERE PurchaseMainId = @mainId;

-- 沒問題就 COMMIT，有問題就 ROLLBACK
-- COMMIT;
-- ROLLBACK;
