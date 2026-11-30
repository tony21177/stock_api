namespace stock_api.Controllers.Request
{
    /// <summary>
    /// 修改已送出的品質確效單。
    /// 採部分更新：欄位為 null(沒送)代表不更動，有送值才會更新；要清空請送空字串。
    /// </summary>
    public class UpdateQcRequest
    {
        public string MainId { get; set; } = null!;

        public string? ValidationType { get; set; }
        public string? ValidationMethod { get; set; }
        public string? ValidationItemName { get; set; }
        public string? Comment { get; set; }
        public string? FinalResult { get; set; }
        public string? NewLotNumberTestResult { get; set; }
        public string? NewLotNumberTestDocumentId { get; set; }
        public string? NewLotNumberTestCode { get; set; }
        public string? PreTestBarCode { get; set; }
        public string? PreTestResult { get; set; }
        public string? PreTestId { get; set; }
        public string? TeamLeader { get; set; }
        public string? SummaryRemarks { get; set; }
        public string? Tester { get; set; }
        public string? TestingDate { get; set; }
        public string? ConcentrationComment { get; set; }

        // 以 ItemNumber 對應既有明細；只需送要修改的那幾筆與那幾個欄位，沒送的明細不動
        public List<UpdateQcDetail>? Details { get; set; }
        public List<UpdateQcAcceptanceDetail>? AcceptanceDetails { get; set; }

        // 要新增綁定的附件(先透過 api/Qc/attachment/upload 上傳取得)
        public List<string>? AttachmentIds { get; set; }
        // 要從此品質確效單移除的附件
        public List<string>? DeleteAttachmentIds { get; set; }
    }

    public class UpdateQcDetail
    {
        public int ItemNumber { get; set; }
        public string? NewLotResult { get; set; }
        public string? OldLotResult { get; set; }
        public string? AcceptableRange { get; set; }
        public string? ValidationResult { get; set; }
    }

    public class UpdateQcAcceptanceDetail
    {
        public int ItemNumber { get; set; }
        public string? NewLotResult { get; set; }
        public string? AcceptRange { get; set; }
        public string? ValidationResult { get; set; }
    }
}
