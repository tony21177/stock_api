using stock_api.Common.Constant;
using System.ComponentModel.DataAnnotations;

namespace stock_api.Controllers.Request
{
    public class ListMainWithDetailRequest:BaseSearchRequest
    {
        public string? CompId { get; set; }
        public string? MainId { get; set; }
        public string? PurchaseMainId { get; set; }
        public string? InStockId { get; set; } = null!;
        public string? QcStartDate { get; set; }
        public string? QcEndDate { get; set;}
        public string? LotNumber { get; set; }
        public string? LotNumberBatch { get; set; }
        public string? QcType { get; set; }
        /// <summary>
        /// 未傳入時：沒指定 MainId 預設 AGREE(已完成清單)；有指定 MainId 則不過濾狀態(查看單張，含審核中)。
        /// </summary>
        public string? CurrentStatus { get; set; }

        /// <summary>
        /// 此使用者所屬的組別ID。由後端依登入者身分填入，前端傳入的值一律被覆蓋。
        /// 與 <see cref="CurrentUserId"/> 一起構成權責過濾條件。
        /// </summary>
        public List<string>? VisibleGroupIds { get; set; }

        /// <summary>
        /// 登入者的 UserId。由後端填入，前端傳入的值一律被覆蓋。
        /// 用於保留「我是該單指定簽核人」時的可見性。
        /// </summary>
        public string? CurrentUserId { get; set; }
    }
}
