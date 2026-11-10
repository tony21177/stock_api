-- =====================================================================
-- 品項單位變更：此品項所有相關數量與目前在庫數量 * @factor
--
-- 使用方式：
--   1. 確認 @productId、@factor
--   2. 執行「1. 事前檢查」，確認各表筆數、數量正確
--   3. 執行「2. 備份」「3. 更新」「4. 確認結果」
--   4. 結果正確就 COMMIT，否則 ROLLBACK
--
-- 注意：
--   - 會更新所有 CompId 的這個品項；只要改單一單位，請在每個 WHERE 加 AND CompId = '...'
--   - 單價、UnitConversion 等非數量欄位不會動
--   - Workbench 出現 Error 1175 時，先執行 SET SQL_SAFE_UPDATES = 0;
-- =====================================================================

-- ========== 參數 ==========
SET @productId = '68c05e1d-c6f5-498a-8359-d961359e5875-498';
SET @factor    = 2;


-- ========== 1. 事前檢查 ==========
SELECT CompId, ProductId, ProductName, Unit, InStockQuantity, SafeQuantity, MaxSafeQuantity
FROM warehouse_product WHERE ProductId = @productId;

SELECT 'in_stock_item_record'      AS tbl, COUNT(*) AS cnt FROM in_stock_item_record      WHERE ProductId = @productId
UNION ALL SELECT 'out_stock_record',          COUNT(*) FROM out_stock_record          WHERE ProductId = @productId
UNION ALL SELECT 'temp_in_stock_item_record', COUNT(*) FROM temp_in_stock_item_record WHERE ProductId = @productId
UNION ALL SELECT 'temp_out_stock_record',     COUNT(*) FROM temp_out_stock_record     WHERE ProductId = @productId
UNION ALL SELECT 'purchase_sub_item',         COUNT(*) FROM purchase_sub_item         WHERE ProductId = @productId
UNION ALL SELECT 'acceptance_item',           COUNT(*) FROM acceptance_item           WHERE ProductId = @productId
UNION ALL SELECT 'inventory_adjust_item',     COUNT(*) FROM inventory_adjust_item     WHERE ProductId = @productId
UNION ALL SELECT 'reject_item_records',       COUNT(*) FROM reject_item_records       WHERE ProductId = @productId
UNION ALL SELECT 'return_stock_record',       COUNT(*) FROM return_stock_record       WHERE ProductId = @productId
UNION ALL SELECT 'discard_records',           COUNT(*) FROM discard_records           WHERE ProductId = @productId;

-- 批次剩餘量加總應等於 warehouse_product.InStockQuantity（更新前後都應一致）
SELECT CompId,
       SUM(InStockQuantity + AdjustInQuantity - OutStockQuantity - AdjustOutQuantity - RejectQuantity) AS lotRemain
FROM in_stock_item_record WHERE ProductId = @productId GROUP BY CompId;


-- ========== 2. 備份 ==========
DROP TABLE IF EXISTS bak_unit_wp, bak_unit_isir, bak_unit_osr, bak_unit_tisir, bak_unit_tosr,
                     bak_unit_psi, bak_unit_ai, bak_unit_iai, bak_unit_rir, bak_unit_rsr, bak_unit_dr;
CREATE TABLE bak_unit_wp    AS SELECT * FROM warehouse_product         WHERE ProductId = @productId;
CREATE TABLE bak_unit_isir  AS SELECT * FROM in_stock_item_record      WHERE ProductId = @productId;
CREATE TABLE bak_unit_osr   AS SELECT * FROM out_stock_record          WHERE ProductId = @productId;
CREATE TABLE bak_unit_tisir AS SELECT * FROM temp_in_stock_item_record WHERE ProductId = @productId;
CREATE TABLE bak_unit_tosr  AS SELECT * FROM temp_out_stock_record     WHERE ProductId = @productId;
CREATE TABLE bak_unit_psi   AS SELECT * FROM purchase_sub_item         WHERE ProductId = @productId;
CREATE TABLE bak_unit_ai    AS SELECT * FROM acceptance_item           WHERE ProductId = @productId;
CREATE TABLE bak_unit_iai   AS SELECT * FROM inventory_adjust_item     WHERE ProductId = @productId;
CREATE TABLE bak_unit_rir   AS SELECT * FROM reject_item_records       WHERE ProductId = @productId;
CREATE TABLE bak_unit_rsr   AS SELECT * FROM return_stock_record       WHERE ProductId = @productId;
CREATE TABLE bak_unit_dr    AS SELECT * FROM discard_records           WHERE ProductId = @productId;


-- ========== 3. 更新 ==========
START TRANSACTION;

-- 目前在庫數量（安全量/最大量也一併換算；不需要就把這兩行拿掉）
UPDATE warehouse_product
   SET InStockQuantity = InStockQuantity * @factor,
       SafeQuantity    = SafeQuantity    * @factor,
       MaxSafeQuantity = MaxSafeQuantity * @factor
 WHERE ProductId = @productId;

UPDATE in_stock_item_record
   SET OriginalQuantity   = OriginalQuantity   * @factor,
       InStockQuantity    = InStockQuantity    * @factor,
       AdjustInQuantity   = AdjustInQuantity   * @factor,
       AfterQuantity      = AfterQuantity      * @factor,
       OutStockQuantity   = OutStockQuantity   * @factor,
       AdjustOutQuantity  = AdjustOutQuantity  * @factor,
       RejectQuantity     = RejectQuantity     * @factor
 WHERE ProductId = @productId;

UPDATE out_stock_record
   SET ApplyQuantity    = ApplyQuantity    * @factor,
       OriginalQuantity = OriginalQuantity * @factor,
       AfterQuantity    = AfterQuantity    * @factor,
       DiscardQuantity  = DiscardQuantity  * @factor
 WHERE ProductId = @productId;

UPDATE temp_in_stock_item_record
   SET OriginalQuantity = OriginalQuantity * @factor,
       InStockQuantity  = InStockQuantity  * @factor
 WHERE ProductId = @productId;

UPDATE temp_out_stock_record
   SET ApplyQuantity    = ApplyQuantity    * @factor,
       OriginalQuantity = OriginalQuantity * @factor
 WHERE ProductId = @productId;

UPDATE purchase_sub_item
   SET Quantity               = Quantity               * @factor,
       ReceiveQuantity        = ReceiveQuantity        * @factor,
       CurrentInStockQuantity = CurrentInStockQuantity * @factor,
       InStockQuantity        = InStockQuantity        * @factor
 WHERE ProductId = @productId;

UPDATE acceptance_item
   SET AcceptQuantity       = AcceptQuantity       * @factor,
       OrderQuantity        = OrderQuantity        * @factor,
       CurrentTotalQuantity = CurrentTotalQuantity * @factor
 WHERE ProductId = @productId;

UPDATE inventory_adjust_item
   SET BeforeQuantity = BeforeQuantity * @factor,
       AfterQuantity  = AfterQuantity  * @factor
 WHERE ProductId = @productId;

UPDATE reject_item_records
   SET StockQuantityBefore = StockQuantityBefore * @factor,
       StockQuantityAfter  = StockQuantityAfter  * @factor,
       InStockQuantity     = InStockQuantity     * @factor,
       RejectQuantity      = RejectQuantity      * @factor
 WHERE ProductId = @productId;

UPDATE return_stock_record
   SET returnQuantity              = returnQuantity              * @factor,
       InStockQuantityBefore       = InStockQuantityBefore       * @factor,
       InStockQuantityAfter        = InStockQuantityAfter        * @factor,
       OutStockApplyQuantityBefore = OutStockApplyQuantityBefore * @factor,
       OutStockApplyQuantityAfter  = OutStockApplyQuantityAfter  * @factor,
       AfterQuantityBefore         = AfterQuantityBefore         * @factor,
       AfterQuantityAfter          = AfterQuantityAfter          * @factor
 WHERE ProductId = @productId;

UPDATE discard_records
   SET OutStockQuantity = OutStockQuantity * @factor,
       ApplyQuantity    = ApplyQuantity    * @factor
 WHERE ProductId = @productId;


-- ========== 4. 確認結果 ==========
SELECT b.CompId, b.InStockQuantity AS before_qty, w.InStockQuantity AS after_qty
FROM bak_unit_wp b JOIN warehouse_product w ON w.CompId = b.CompId AND w.ProductId = b.ProductId;

SELECT CompId,
       SUM(InStockQuantity + AdjustInQuantity - OutStockQuantity - AdjustOutQuantity - RejectQuantity) AS lotRemain
FROM in_stock_item_record WHERE ProductId = @productId GROUP BY CompId;

-- 正確 → COMMIT;   有問題 → ROLLBACK;
-- COMMIT;
-- ROLLBACK;

-- 確認沒問題一段時間後可刪除備份表：
-- DROP TABLE bak_unit_wp, bak_unit_isir, bak_unit_osr, bak_unit_tisir, bak_unit_tosr,
--            bak_unit_psi, bak_unit_ai, bak_unit_iai, bak_unit_rir, bak_unit_rsr, bak_unit_dr;
