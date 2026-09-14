namespace stock_api.Controllers.Request
{
    public class ListUnDoneQcLotRequest: BaseSearchRequest
    {
        public string? CompId { get; set; }
        public string? GroupId { get; set; }

        /// <summary>
        /// 此使用者可檢視的組別ID。由後端依登入者身分填入，前端傳入的值一律被覆蓋。
        /// 內容為「我所屬的組別」聯集「我被指定為簽核人的組別」。
        /// null 代表不套用組別限制(僅供內部呼叫使用)；空集合代表沒有可檢視的組別，回傳空清單。
        /// </summary>
        public List<string>? VisibleGroupIds { get; set; }
    }
}
