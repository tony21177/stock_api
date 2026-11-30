using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Org.BouncyCastle.Asn1.Ocsp;
using stock_api.Common.Constant;
using stock_api.Common.Settings;
using stock_api.Common.Utils;
using stock_api.Controllers.Request;
using stock_api.Models;
using stock_api.Service.ValueObject;
using stock_api.Utils;
using System.Transactions;
using System.Diagnostics;

namespace stock_api.Service
{
    public class QcService
    {
        private readonly StockDbContext _dbContext;
        private readonly IMapper _mapper;
        private readonly ILogger<QcService> _logger;
        private readonly SmtpSettings _smtpSettings;
        private readonly EmailService _emailService;
        private readonly MemberService _memberService;

        public QcService(StockDbContext dbContext, IMapper mapper, ILogger<QcService> logger, EmailService emailService, MemberService memberService, SmtpSettings smtpSettings)
        {
            _dbContext = dbContext;
            _mapper = mapper;
            _logger = logger;
            _emailService = emailService;
            _memberService = memberService;
            _smtpSettings = smtpSettings;
        }


        public (List<UnDoneQcLot>, int) ListUnDoneQcLotList(ListUnDoneQcLotRequest request)
        {
            var sw = Stopwatch.StartNew();

            // 不再限制 IsActive==true，停用品項尚未 QC 的批次也要列出
            var needQcProductList = _dbContext.WarehouseProducts.Where(p => p.IsNeedAcceptProcess == true && p.QcType != CommonConstants.QcTypeConstants.NONE).ToList();
            var needQcProductIdList = needQcProductList.Select(p => p.ProductId).ToList();
            // 入庫日早於 QcInStockCutoff 的批次視為已結案，不列入待完成清單
            var unDoneLotNumberQcInStockRecords = _dbContext.InStockItemRecords.Where(i => i.CompId == request.CompId && i.QcTestStatus == CommonConstants.QcTestStatus.NONE
            && i.IsNeedQc == true && i.QcType != CommonConstants.QcTypeConstants.NONE
            && i.CreatedAt != null && i.CreatedAt >= CommonConstants.QcInStockCutoff).ToList();
            unDoneLotNumberQcInStockRecords = unDoneLotNumberQcInStockRecords.Where(r => needQcProductIdList.Contains(r.ProductId)).ToList();
            var unDoneLotNumberQcInStockIdList = unDoneLotNumberQcInStockRecords.Select(r => r.InStockId).ToList();
            List<UnDoneQcLot> unDoneQcLotList = new();
            foreach (var inStockItemRecord in unDoneLotNumberQcInStockRecords)
            {
                var matchedProduct = needQcProductList.Where(p => p.ProductId == inStockItemRecord.ProductId).FirstOrDefault();
                var unDoneQcLot = new UnDoneQcLot()
                {
                    ProductId = inStockItemRecord.ProductId,
                    ProductCode = inStockItemRecord.ProductCode,
                    ProductName = inStockItemRecord.ProductName,
                    LotNumber = inStockItemRecord.LotNumber,
                    LotNumberBatch = inStockItemRecord.LotNumberBatch,
                    QcType = matchedProduct.QcType,
                    ValidationMethod = matchedProduct.ValidationMethod,
                    QcTestStatus = inStockItemRecord.QcTestStatus,
                    ProductModel = matchedProduct.ProductModel,
                    InStockTime = inStockItemRecord.CreatedAt,
                    InStockUserId = inStockItemRecord.UserId,
                    InStockUserName = inStockItemRecord.UserName,
                    GroupIdList = matchedProduct.GroupIds == null ? null : matchedProduct.GroupIds.Split(",", StringSplitOptions.RemoveEmptyEntries).ToList(),
                    GroupNameList = matchedProduct.GroupNames == null ? null : matchedProduct.GroupNames.Split(",", StringSplitOptions.RemoveEmptyEntries).ToList(),
                };
                unDoneQcLotList.Add(unDoneQcLot);
            }


            // 表示新批號一定要做確效
            var newLotNumberInStockIdList = _dbContext.ProductNewLotnumberViews.ToList().Where(e => e.LotNumber != "N/A" && e.CompId == request.CompId).ToList().Select(e => e.InStockId).ToList();
            var newLotNumberInStockItems = _dbContext.InStockItemRecords.Where(i => newLotNumberInStockIdList.Contains(i.InStockId) && i.QcTestStatus == CommonConstants.QcTestStatus.NONE
            && i.CreatedAt != null && i.CreatedAt >= CommonConstants.QcInStockCutoff).ToList();
            var allProducts = _dbContext.WarehouseProducts.ToList();
            foreach (var inStockItemRecord in newLotNumberInStockItems)
            {
                if (unDoneLotNumberQcInStockIdList.Contains(inStockItemRecord.InStockId)) continue;
                var matchedProduct = allProducts.Where(p => p.ProductId == inStockItemRecord.ProductId).FirstOrDefault();
                if (matchedProduct.IsNeedAcceptProcess == false || matchedProduct.QcType == CommonConstants.QcTypeConstants.NONE) continue;
                var unDoneQcLot = new UnDoneQcLot()
                {
                    ProductId = inStockItemRecord.ProductId,
                    ProductCode = inStockItemRecord.ProductCode,
                    ProductName = inStockItemRecord.ProductName,
                    LotNumber = inStockItemRecord.LotNumber,
                    LotNumberBatch = inStockItemRecord.LotNumberBatch,
                    QcType = matchedProduct.QcType,
                    ValidationMethod = matchedProduct.ValidationMethod,
                    QcTestStatus = inStockItemRecord.QcTestStatus,
                    ProductModel = matchedProduct.ProductModel,
                    InStockTime = inStockItemRecord.CreatedAt,
                    AcceptedAt = inStockItemRecord.CreatedAt,
                    InStockUserId = inStockItemRecord.UserId,
                    InStockUserName = inStockItemRecord.UserName,
                    GroupIdList = matchedProduct.GroupIds == null ? null : matchedProduct.GroupIds.Split(",", StringSplitOptions.RemoveEmptyEntries).ToList(),
                    GroupNameList = matchedProduct.GroupNames == null ? null : matchedProduct.GroupNames.Split(",", StringSplitOptions.RemoveEmptyEntries).ToList(),
                };
                unDoneQcLotList.Add(unDoneQcLot);
            }
            if (unDoneQcLotList.Select(e => e.LotNumberBatch).Contains("000000005610"))
            {
                var test = 123;
            }

            // 權責過濾：只保留品項組別落在使用者可檢視範圍內的批次。
            // VisibleGroupIds 由 Controller 依登入者身分填入(所屬組別 ∪ 被指定簽核的組別)。
            // 空集合代表沒有可檢視的組別，結果為空；只有 null 才不套用限制。
            if (request.VisibleGroupIds != null)
            {
                unDoneQcLotList = unDoneQcLotList
                    .Where(e => e.GroupIdList != null
                        && e.GroupIdList.Any(groupId => request.VisibleGroupIds.Contains(groupId)))
                    .ToList();
            }
            if (request.GroupId != null)
            {
                unDoneQcLotList = unDoneQcLotList.Where(e => e.GroupIdList != null && string.Join(" ", e.GroupIdList).Contains(request.GroupId)).ToList();
            }
            if (request.Keywords != null)
            {
                unDoneQcLotList = unDoneQcLotList.Where(e => e.IsContainKeywords(request.Keywords)).ToList();
            }


            string? orderByField = request.PaginationCondition.OrderByField;
            if (orderByField == null)
            {
                orderByField = "AcceptedAt";
            }
            orderByField = StringUtils.CapitalizeFirstLetter(orderByField);
            if (request.PaginationCondition.IsDescOrderBy)
            {
                switch (orderByField)
                {
                    case "ProductName":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.ProductName).ToList();
                        break;
                    case "ProductCode":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.ProductCode).ToList();
                        break;
                    case "LotNumber":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.LotNumber).ToList();
                        break;
                    case "LotNumberBatch":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.LotNumberBatch).ToList();
                        break;
                    case "QcType":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.QcType).ToList();
                        break;
                    case "PurchaseMainId":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.PurchaseMainId).ToList();
                        break;
                    case "AcceptUserName":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.AcceptUserName).ToList();
                        break;
                    case "AcceptedAt":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.AcceptedAt).ToList();
                        break;
                    case "InStockTime":
                        unDoneQcLotList = unDoneQcLotList.OrderByDescending(item => item.AcceptedAt).ToList();
                        break;
                }
            }
            else
            {
                switch (orderByField)
                {
                    case "ProductName":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.ProductName).ToList();
                        break;
                    case "ProductCode":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.ProductCode).ToList();
                        break;
                    case "LotNumber":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.LotNumber).ToList();
                        break;
                    case "LotNumberBatch":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.LotNumberBatch).ToList();
                        break;
                    case "QcType":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.QcType).ToList();
                        break;
                    case "PurchaseMainId":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.PurchaseMainId).ToList();
                        break;
                    case "AcceptUserName":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.AcceptUserName).ToList();
                        break;
                    case "AcceptedAt":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.AcceptedAt).ToList();
                        break;
                    case "InStockTime":
                        unDoneQcLotList = unDoneQcLotList.OrderBy(item => item.AcceptedAt).ToList();
                        break;
                }
            }
            int totalPages = 0;
            int totalItems = unDoneQcLotList.Count;
            totalPages = (int)Math.Ceiling((double)totalItems / request.PaginationCondition.PageSize);
            unDoneQcLotList = unDoneQcLotList.Skip((request.PaginationCondition.Page - 1) * request.PaginationCondition.PageSize).Take(request.PaginationCondition.PageSize).ToList();

            sw.Stop();
            _logger.LogInformation("[QcService.ListUnDoneQcLotList] elapsed: {ms}ms, resultCount: {count}", sw.ElapsedMilliseconds, unDoneQcLotList.Count);
            
            return (unDoneQcLotList, totalPages);
        }

        public (bool, string?) CreateQcValidation(QcValidationMain newQcValidationMain, List<QcValidationDetail> newQcValidationDetailList
            , List<QcAcceptanceDetail> newQcAcceptanceDetail, List<QcValidationFlowSettingVo> qcValidationFlowSettings,InStockItemRecord inStockItemRecord, CreateQcRequest request)
        {
            using var scope = new TransactionScope();
            try
            {
                _dbContext.QcValidationMains.Add(newQcValidationMain);
                _dbContext.QcValidationDetails.AddRange(newQcValidationDetailList);
                _dbContext.QcAcceptanceDetails.AddRange(newQcAcceptanceDetail);
                List<QcFlow> qcFlows = new List<QcFlow>();
                DateTime submitedAt = DateTime.Now;

                foreach (var flow in qcValidationFlowSettings)
                {
                    qcFlows.Add(new QcFlow
                    {
                        FlowId = Guid.NewGuid().ToString(),
                        CompId = newQcValidationMain.CompId,
                        MainId = newQcValidationMain.MainId,
                        Status = CommonConstants.QcFlowStatus.WAIT,
                        ReviewCompId = newQcValidationMain.CompId,
                        ReviewUserId = flow.ReviewUserId,
                        ReviewUserName = flow.ReviewUserName,
                        ReviewGroupId = flow.ReviewGroupId,
                        ReviewGroupName = flow.ReviewGroupName,
                        Answer = CommonConstants.PurchaseFlowAnswer.EMPTY,
                        Sequence = flow.Sequence,
                        SubmitAt = submitedAt,
                    });
                }
                
                // 彰化醫院要求若此批號是舊批號 則不需經過主任審核(移除最後一關)
                // 查不到 view 時預設當「新批號」(保留主任審核),與 qc/list 判斷一致
                var isNewLotNumber = _dbContext.InStockItemRecordNewLotNumberVews.Where(i => i.InStockId == inStockItemRecord.InStockId).FirstOrDefault()?.IsNewLotNumber ?? true;
                if (isNewLotNumber == false && qcFlows.Count > 1)
                {

                    var maxSequenceFlow = qcFlows.OrderByDescending(f => f.Sequence).FirstOrDefault();
                    if (maxSequenceFlow != null)
                    {
                        qcFlows.Remove(maxSequenceFlow);
                    }
                }
                _dbContext.QcFlows.AddRange(qcFlows);
                

                var firstFlow = qcFlows.OrderBy(s => s.Sequence).FirstOrDefault();
                DateTime now = DateTime.Now;
                string title = $"品質確效單:{string.Concat(DateTimeHelper.FormatDateStringForEmail(now), firstFlow.MainId)} 需要您審核";
                string content = $"<a href={_smtpSettings.Domain}/qc_detail/{firstFlow.MainId}>{firstFlow.MainId}</a>";
                SendMailByFlowSetting(firstFlow, title, content);

                if (firstFlow != null)
                {
                    title = "品質確效單需要審核";
                    var receiver = _memberService.GetMembersByUserId(firstFlow.ReviewUserId);
                    EmailNotify emailNotify = new EmailNotify()
                    {
                        Title = title,
                        Content = content,
                        UserId = firstFlow.ReviewUserId,
                        Email = receiver.Email,
                        PurchaseNumber = firstFlow.MainId,
                        Type = CommonConstants.EmailNotifyType.QC
                    };
                    // 不須寄信
                    //_emailService.AddEmailNotify(emailNotify);
                }

                // 不須寄信
                //if (newQcValidationMain.QcType == CommonConstants.QcTypeConstants.LOT_NUMBER)
                //{
                //    // 更新QcTestStatus成DONE表示已做過確效
                //    _dbContext.InStockItemRecords.Where(i => i.IsNeedQc == true && i.QcType == CommonConstants.QcTypeConstants.LOT_NUMBER && i.LotNumber == newQcValidationMain.LotNumber)
                //        .ExecuteUpdate(item => item.SetProperty(x => x.QcTestStatus, CommonConstants.QcTestStatus.DONE));
                //}
                //if (newQcValidationMain.QcType == CommonConstants.QcTypeConstants.LOT_NUMBER_BATCH)
                //{
                //    _dbContext.InStockItemRecords.Where(i => i.IsNeedQc == true && i.QcType == CommonConstants.QcTypeConstants.LOT_NUMBER_BATCH && i.LotNumberBatch == newQcValidationMain.LotNumberBatch)
                //        .ExecuteUpdate(item => item.SetProperty(x => x.QcTestStatus, CommonConstants.QcTestStatus.DONE));
                //}

                // 只將「自己這批」(同 LotNumberBatch)設為 DONE，不再連動同 LotNumber 的其他批次
                if (!string.IsNullOrEmpty(request.LotNumber))
                {
                    _dbContext.InStockItemRecords.Where(i=> i.LotNumberBatch == newQcValidationMain.LotNumberBatch)
                        .ExecuteUpdate(item => item.SetProperty(x => x.QcTestStatus, CommonConstants.QcTestStatus.DONE));
                }

                // 綁定附件(限尚未綁定者，避免同一附件被兩張單搶用)
                if (request.AttachmentIds != null && request.AttachmentIds.Count > 0)
                {
                    int boundCount = _dbContext.QcValidationAttachments
                        .Where(a => request.AttachmentIds.Contains(a.AttId) && a.CompId == newQcValidationMain.CompId && a.MainId == null)
                        .ExecuteUpdate(a => a.SetProperty(x => x.MainId, newQcValidationMain.MainId));
                    if (boundCount != request.AttachmentIds.Count)
                    {
                        return (false, "附件不存在或已被使用，請重新上傳附件");
                    }
                }

                _dbContext.SaveChanges();
                scope.Complete();
                return (true, null);
            }
            catch (Exception ex)
            {
                _logger.LogError("事務失敗[CreateQcValidation]：{msg}", ex);
                return (false, ex.Message);
            }

        }

        public List<QcFlow> GetFlowsByMainId(string mainId)
        {
            return _dbContext.QcFlows.Where(f => f.MainId == mainId).OrderBy(f => f.Sequence).ToList();
        }

        /// <summary>
        /// 修改審核中的品質確效單(部分更新)。
        /// request 中為 null 的欄位代表沒送，不更動；明細以 ItemNumber 對應，沒送的明細也不動。
        /// 有實際異動時會寫一筆 QcFlowLog(Action = MODIFY)記錄修改者與異動欄位。
        /// </summary>
        /// <returns>(是否成功, 錯誤訊息, 交易成功後需刪除的附件實體檔案路徑)</returns>
        public (bool, string?, List<string>) UpdateQcValidation(QcValidationMain main, UpdateQcRequest request, WarehouseMember modifier)
        {
            var changedFields = new List<string>();
            var filePathsToDelete = new List<string>();

            // 有送值且與原值不同才更新
            void Apply(string fieldName, string? newValue, string? oldValue, Action<string> setter)
            {
                if (newValue == null || newValue == oldValue) return;
                setter(newValue);
                changedFields.Add(fieldName);
            }

            using var scope = new TransactionScope();
            try
            {
                Apply("validationType", request.ValidationType, main.ValidationType, v => main.ValidationType = v);
                Apply("validationMethod", request.ValidationMethod, main.ValidationMethod, v => main.ValidationMethod = v);
                Apply("validationItemName", request.ValidationItemName, main.ValidationItemName, v => main.ValidationItemName = v);
                Apply("comment", request.Comment, main.Comment, v => main.Comment = v);
                Apply("finalResult", request.FinalResult, main.FinalResult, v => main.FinalResult = v);
                Apply("newLotNumberTestResult", request.NewLotNumberTestResult, main.NewLotNumberTestResult, v => main.NewLotNumberTestResult = v);
                Apply("newLotNumberTestDocumentId", request.NewLotNumberTestDocumentId, main.NewLotNumberTestDocumentId, v => main.NewLotNumberTestDocumentId = v);
                Apply("newLotNumberTestCode", request.NewLotNumberTestCode, main.NewLotNumberTestCode, v => main.NewLotNumberTestCode = v);
                Apply("preTestBarCode", request.PreTestBarCode, main.PreTestBarCode, v => main.PreTestBarCode = v);
                Apply("preTestResult", request.PreTestResult, main.PreTestResult, v => main.PreTestResult = v);
                Apply("preTestId", request.PreTestId, main.PreTestId, v => main.PreTestId = v);
                Apply("teamLeader", request.TeamLeader, main.TeamLeader, v => main.TeamLeader = v);
                Apply("summaryRemarks", request.SummaryRemarks, main.SummaryRemarks, v => main.SummaryRemarks = v);
                Apply("tester", request.Tester, main.Tester, v => main.Tester = v);
                Apply("testingDate", request.TestingDate, main.TestingDate, v => main.TestingDate = v);
                Apply("concentrationComment", request.ConcentrationComment, main.ConcentrationComment, v => main.ConcentrationComment = v);

                if (request.Details != null && request.Details.Count > 0)
                {
                    var existingDetails = _dbContext.QcValidationDetails.Where(d => d.MainId == main.MainId).ToList();
                    foreach (var reqDetail in request.Details)
                    {
                        var detail = existingDetails.FirstOrDefault(d => d.ItemNumber == reqDetail.ItemNumber);
                        if (detail == null)
                        {
                            detail = new QcValidationDetail { MainId = main.MainId, ItemNumber = reqDetail.ItemNumber };
                            _dbContext.QcValidationDetails.Add(detail);
                            existingDetails.Add(detail);
                        }
                        string prefix = $"details[{reqDetail.ItemNumber}].";
                        int changedCountBefore = changedFields.Count;
                        Apply(prefix + "newLotResult", reqDetail.NewLotResult, detail.NewLotResult, v => detail.NewLotResult = v);
                        Apply(prefix + "oldLotResult", reqDetail.OldLotResult, detail.OldLotResult, v => detail.OldLotResult = v);
                        if (changedFields.Count != changedCountBefore)
                        {
                            // 定量差距由新舊批號結果計算而來，與建單時(QcDetail.QuantityDiff)規則一致
                            detail.QuantityDiff = decimal.TryParse(detail.NewLotResult, out decimal newLot) && decimal.TryParse(detail.OldLotResult, out decimal oldLot)
                                ? (newLot - oldLot).ToString()
                                : null;
                        }
                        Apply(prefix + "acceptableRange", reqDetail.AcceptableRange, detail.AcceptableRange, v => detail.AcceptableRange = v);
                        Apply(prefix + "validationResult", reqDetail.ValidationResult, detail.ValidationResult, v => detail.ValidationResult = v);
                    }
                }

                if (request.AcceptanceDetails != null && request.AcceptanceDetails.Count > 0)
                {
                    var existingAcceptanceDetails = _dbContext.QcAcceptanceDetails.Where(d => d.MainId == main.MainId).ToList();
                    foreach (var reqDetail in request.AcceptanceDetails)
                    {
                        var detail = existingAcceptanceDetails.FirstOrDefault(d => d.ItemNumber == reqDetail.ItemNumber);
                        if (detail == null)
                        {
                            detail = new QcAcceptanceDetail { MainId = main.MainId, ItemNumber = reqDetail.ItemNumber };
                            _dbContext.QcAcceptanceDetails.Add(detail);
                            existingAcceptanceDetails.Add(detail);
                        }
                        string prefix = $"acceptanceDetails[{reqDetail.ItemNumber}].";
                        Apply(prefix + "newLotResult", reqDetail.NewLotResult, detail.NewLotResult, v => detail.NewLotResult = v);
                        Apply(prefix + "acceptRange", reqDetail.AcceptRange, detail.AcceptRange, v => detail.AcceptRange = v);
                        Apply(prefix + "validationResult", reqDetail.ValidationResult, detail.ValidationResult, v => detail.ValidationResult = v);
                    }
                }

                // 移除附件：必須是綁在這張單上的附件
                var deleteAttachmentIds = request.DeleteAttachmentIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList() ?? new List<string>();
                if (deleteAttachmentIds.Count > 0)
                {
                    var attachmentsToDelete = _dbContext.QcValidationAttachments
                        .Where(a => deleteAttachmentIds.Contains(a.AttId) && a.MainId == main.MainId).ToList();
                    if (attachmentsToDelete.Count != deleteAttachmentIds.Count)
                    {
                        return (false, "要移除的附件不存在或不屬於此品質確效單", new List<string>());
                    }
                    _dbContext.QcValidationAttachments.RemoveRange(attachmentsToDelete);
                    filePathsToDelete.AddRange(attachmentsToDelete.Select(a => a.FilePath));
                    changedFields.Add($"移除附件({string.Join(",", attachmentsToDelete.Select(a => a.FileName))})");
                }

                // 新增附件：必須是本人上傳、同組織且尚未綁定其他品質確效單(與建單規則一致)
                var addAttachmentIds = request.AttachmentIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList() ?? new List<string>();
                if (addAttachmentIds.Count > 0)
                {
                    var attachmentsToBind = _dbContext.QcValidationAttachments
                        .Where(a => addAttachmentIds.Contains(a.AttId) && a.CompId == main.CompId && a.MainId == null && a.CreatorId == modifier.UserId).ToList();
                    if (attachmentsToBind.Count != addAttachmentIds.Count)
                    {
                        return (false, "附件不存在或已被使用，請重新上傳附件", new List<string>());
                    }
                    attachmentsToBind.ForEach(a => a.MainId = main.MainId);
                    changedFields.Add($"新增附件({string.Join(",", attachmentsToBind.Select(a => a.FileName))})");
                }

                if (changedFields.Count == 0)
                {
                    // 沒有任何異動，不寫紀錄
                    return (true, null, new List<string>());
                }

                GetCurrentPendingSequenceByMainIdList(new List<string> { main.MainId }).TryGetValue(main.MainId, out int pendingSequence);
                string remarks = "修改：" + string.Join("、", changedFields);
                if (remarks.Length > 300)
                {
                    remarks = remarks.Substring(0, 297) + "...";
                }
                _dbContext.QcFlowLogs.Add(new QcFlowLog
                {
                    LogId = Guid.NewGuid().ToString(),
                    CompId = main.CompId,
                    MainId = main.MainId,
                    UserId = modifier.UserId,
                    UserName = modifier.DisplayName,
                    Sequence = pendingSequence,
                    Action = CommonConstants.QcFlowLogAction.MODIFY,
                    Remarks = remarks
                });

                _dbContext.SaveChanges();
                scope.Complete();
                return (true, null, filePathsToDelete);
            }
            catch (Exception ex)
            {
                _logger.LogError("事務失敗[UpdateQcValidation]：{msg}", ex);
                return (false, ex.Message, new List<string>());
            }
        }

        public (List<QcValidationMain>, int) ListQcMain(ListMainWithDetailRequest request)
        {
            IQueryable<QcValidationMain> query = _dbContext.QcValidationMains;
            // 入庫日早於 QcInStockCutoff 的批次視為已結案，不列入品質確效清單
            query = query.Where(h => h.InStockTime >= CommonConstants.QcInStockCutoff);
            if (request.CompId != null)
            {
                query = query.Where(h => h.CompId == request.CompId);
            }
            // 權責過濾，符合下列任一條件即可檢視：
            //   (1) 該品項所屬組別是我負責的組別       —— 與待完成清單的判斷一致
            //   (2) 該單的簽核組別是我所屬的組別
            //   (3) 我本人就是該單的指定簽核人         —— 簽核人未必隸屬於該組別
            // 以 subquery 下推到 SQL，分頁的 totalPages 才會正確。
            if (request.CurrentUserId != null)
            {
                var visibleGroupIds = request.VisibleGroupIds ?? new List<string>();
                var currentUserId = request.CurrentUserId;

                // 品項的 GroupIds 是逗號分隔字串，無法在 SQL 內正確比對單一組別，
                // 因此先取出本公司品項的組別於記憶體展開，再以 ProductId 清單下推。
                var visibleProductIds = _dbContext.WarehouseProducts
                    .Where(p => p.CompId == request.CompId && p.GroupIds != null && p.GroupIds != "")
                    .Select(p => new { p.ProductId, p.GroupIds })
                    .ToList()
                    .Where(p => p.GroupIds!.Split(",", StringSplitOptions.RemoveEmptyEntries)
                        .Any(groupId => visibleGroupIds.Contains(groupId)))
                    .Select(p => p.ProductId)
                    .ToList();

                query = query.Where(h => visibleProductIds.Contains(h.ProductId)
                    || _dbContext.QcFlows.Any(f => f.MainId == h.MainId
                        && (f.ReviewUserId == currentUserId
                            || (f.ReviewGroupId != null && visibleGroupIds.Contains(f.ReviewGroupId)))));
            }
            if (request.MainId != null)
            {
                query = query.Where(h => h.MainId == request.MainId);
            }
            if (request.PurchaseMainId != null)
            {
                query = query.Where(h => h.PurchaseMainId == request.PurchaseMainId);
            }
            if (request.InStockId != null)
            {
                query = query.Where(h => h.InStockId == request.InStockId);
            }
            if (request.QcStartDate != null)
            {
                var startDateTime = DateTimeHelper.ParseDateString(request.QcStartDate);
                query = query.Where(h => h.CreatedAt >= startDateTime);
            }
            if (request.QcEndDate != null)
            {
                var endDateTime = DateTimeHelper.ParseDateString(request.QcEndDate).Value.AddDays(1);
                query = query.Where(h => h.CreatedAt < endDateTime);
            }
            if (request.LotNumber != null)
            {
                query = query.Where(h => h.LotNumber == request.LotNumber);
            }
            if (request.LotNumberBatch != null)
            {
                query = query.Where(h => h.LotNumberBatch == request.LotNumberBatch);
            }
            if (request.QcType != null)
            {
                query = query.Where(h => h.QcType == request.QcType);
            }
            if (request.CurrentStatus != null )
            {
                if (request.CurrentStatus == CommonConstants.QcCurrentStatus.AGREE)
                {
                    query = query.Where(h => h.CurrentStatus==request.CurrentStatus||h.CurrentStatus==CommonConstants.QcCurrentStatus.CLOSE);
                }
                else
                {
                    query = query.Where(h => h.CurrentStatus == request.CurrentStatus);
                }
            }

            if (!string.IsNullOrEmpty(request.Keywords))
            {
                query = query.Where(h =>
                h.MainId.Contains(request.MainId)
                || h.PurchaseMainId.Contains(request.Keywords)
                || h.PurchaseSubItemId.Contains(request.Keywords)
                || h.InStockId.Contains(request.Keywords)
                || h.InStockUserName.Contains(request.Keywords)
                || h.ProductCode.Contains(request.Keywords)
                || h.ProductName.Contains(request.Keywords)
                || h.ProductSpec.Contains(request.Keywords)
                || h.LotNumber.Contains(request.Keywords)
                || h.LotNumberBatch.Contains(request.Keywords)
                || h.ValidationType.Contains(request.Keywords)
                || h.ValidationMethod.Contains(request.Keywords)
                || h.ValidationItemName.Contains(request.Keywords)
                || h.Comment.Contains(request.Keywords)
                || h.QcType.Contains(request.Keywords)
                );
            }
            int totalPages = 0;
            if (request.PaginationCondition.OrderByField == null) request.PaginationCondition.OrderByField = "CreatedAt";
            if (request.PaginationCondition.IsDescOrderBy)
            {
                var orderByField = StringUtils.CapitalizeFirstLetter(request.PaginationCondition.OrderByField);
                query = orderByField switch
                {
                    "AcceptedAt" => query.OrderByDescending(h => h.InStockTime),
                    "ProductCode" => query.OrderByDescending(h => h.ProductCode),
                    "LotNumber" => query.OrderByDescending(h => h.LotNumber),
                    "LotNumberBatch" => query.OrderByDescending(h => h.LotNumberBatch),
                    "ValidationType" => query.OrderByDescending(h => h.ValidationType),
                    "ValidationMethod" => query.OrderByDescending(h => h.ValidationMethod),
                    "ValidationItemName" => query.OrderByDescending(h => h.ValidationItemName),
                    "QcType" => query.OrderByDescending(h => h.QcType),
                    "CreatedAt" => query.OrderByDescending(h => h.CreatedAt),
                    "UpdatedAt" => query.OrderByDescending(h => h.UpdatedAt),
                    _ => query.OrderByDescending(h => h.CreatedAt),
                };
            }
            else
            {
                var orderByField = StringUtils.CapitalizeFirstLetter(request.PaginationCondition.OrderByField);
                query = orderByField switch
                {
                    "AcceptedAt" => query.OrderBy(h => h.InStockTime),
                    "ProductCode" => query.OrderBy(h => h.ProductCode),
                    "LotNumber" => query.OrderBy(h => h.LotNumber),
                    "LotNumberBatch" => query.OrderBy(h => h.LotNumberBatch),
                    "ValidationType" => query.OrderBy(h => h.ValidationType),
                    "ValidationMethod" => query.OrderBy(h => h.ValidationMethod),
                    "ValidationItemName" => query.OrderBy(h => h.ValidationItemName),
                    "QcType" => query.OrderBy(h => h.QcType),
                    "CreatedAt" => query.OrderBy(h => h.CreatedAt),
                    "UpdatedAt" => query.OrderBy(h => h.UpdatedAt),
                    _ => query.OrderBy(h => h.CreatedAt),
                };
            }
            int totalItems = query.Count();
            totalPages = (int)Math.Ceiling((double)totalItems / request.PaginationCondition.PageSize);
            query = query.Skip((request.PaginationCondition.Page - 1) * request.PaginationCondition.PageSize).Take(request.PaginationCondition.PageSize);
            return (query.ToList(), totalPages);
        }

        public List<QcValidationDetail> GetQcDetailsByMainIdList(List<string> mainIdList)
        {
            return _dbContext.QcValidationDetails.Where(d => mainIdList.Contains(d.MainId)).ToList();
        }

        public List<QcAcceptanceDetail> GetQcAcceptanceDetailsByMainIdList(List<string> mainIdList)
        {
            return _dbContext.QcAcceptanceDetails.Where(d => mainIdList.Contains(d.MainId)).ToList();
        }


        private async Task SendMailByFlowSetting(QcFlow qcFlow, String title, String content)
        {
            //var receiver = _memberService.GetMembersByUserId(qcFlow.ReviewUserId);
            //if (receiver != null)
            //{

            //    if (!string.IsNullOrEmpty(receiver.Email))
            //    {
            //        await _emailService.SendAsync(title, content, receiver.Email);
            //        _logger.LogInformation("[寄信]標題:{title},收件者:{email}", title, receiver.Email);
            //    }

            //}
        }

        public List<QcFlowWithAgentsVo> GetQcFlowListWithAgentsByMainIdList(List<string> mainIdList)
        {
            var result = from f in _dbContext.QcFlows
                         join m in _dbContext.WarehouseMembers on f.ReviewUserId equals m.UserId
                         where mainIdList.Contains(f.MainId)
                         select new QcFlowWithAgentsVo
                         {
                             FlowId = f.FlowId,
                             CompId = f.CompId,
                             MainId = f.MainId,
                             Reason = f.Reason,
                             Status = f.Status,
                             ReviewCompId = f.ReviewCompId,
                             ReviewUserId = f.ReviewUserId,
                             ReviewUserName = f.ReviewUserName,
                             ReviewGroupId = f.ReviewGroupId,
                             ReviewGroupName = f.ReviewGroupName,
                             Answer = f.Answer,
                             Sequence = f.Sequence,
                             ReadAt = f.ReadAt,
                             SubmitAt = f.SubmitAt,
                             CreatedAt = f.CreatedAt,
                             UpdatedAt = f.UpdatedAt,
                             Agents = m.Agents,
                             AgentNames = m.AgentNames,
                         };

            var list = result.ToList();
            list.ForEach(flow =>
            {
                if (!flow.Agents.IsNullOrEmpty())
                {
                    flow.ReviewAgentIds = flow.Agents.Split(",", StringSplitOptions.None).ToList();
                    flow.ReviewAgentNames = flow.AgentNames.Split(",", StringSplitOptions.None).ToList();
                }


            });
            return list;
        }


        public List<QcFlowLog> GetQcFlowLogsByMainId(string mainId)
        {
            return _dbContext.QcFlowLogs.Where(l => l.MainId == mainId).ToList();
        }

        public QcValidationMain? GetQcMainsByMainId(string mainId)
        {
            return _dbContext.QcValidationMains.Where(m => m.MainId == mainId).FirstOrDefault();
        }

        public List<QcFlowLog> GetQcFlowLogsByMainIdList(List<string> mainIdList)
        {
            return _dbContext.QcFlowLogs.Where(l => mainIdList.Contains(l.MainId)).ToList();
        }

        public List<QcValidationMain> GetQcMainsByMainIdList(List<string> mainIdList)
        {
            return _dbContext.QcValidationMains.Where(m => mainIdList.Contains(m.MainId)).ToList();
        }

        public List<QcFlow> GetFlowsByUserId(string userId)
        {
            return _dbContext.QcFlows.Where(f => f.ReviewUserId == userId).ToList();

        }

        /// <summary>
        /// 取得「我所屬組別負責簽核」或「我本人就是指定簽核人」的 flow。
        /// 前者讓同組人員都看得到該組的待審單據；
        /// 後者是必要的保險 —— 簽核人不一定被設定在自己負責簽核的組別裡
        /// (例：張羽婷是生化免疫組的簽核人，但她的 GroupIds 只有生化檢驗)，
        /// 若只比對組別會導致簽核人看不到自己該簽的單。
        /// </summary>
        public List<QcFlow> GetFlowsByReviewGroupIdsOrReviewUserId(List<string>? reviewGroupIds, string userId)
        {
            var groupIds = reviewGroupIds ?? new List<string>();

            return _dbContext.QcFlows
                .Where(f => f.ReviewUserId == userId
                    || (f.ReviewGroupId != null && groupIds.Contains(f.ReviewGroupId)))
                .ToList();
        }

        /// <summary>
        /// 取得每張單「目前待簽的關卡」(Sequence)。
        /// 判斷方式：該單所有 Answer 尚未填寫的 flow 中，Sequence 最小的那一關。
        /// 建單時 Answer 為空字串，退回(BACK)時也會把前一關的 Answer 清空，因此可正確反映退回後的關卡。
        /// 已完成/已駁回的單不會有 Answer 為空的 flow，不會出現在回傳結果中。
        /// </summary>
        /// <returns>MainId => 目前待簽關卡的 Sequence</returns>
        public Dictionary<string, int> GetCurrentPendingSequenceByMainIdList(List<string> mainIdList)
        {
            if (mainIdList == null || mainIdList.Count == 0) return new Dictionary<string, int>();

            return _dbContext.QcFlows
                .Where(f => mainIdList.Contains(f.MainId) && (f.Answer == null || f.Answer == ""))
                .GroupBy(f => f.MainId)
                .Select(g => new { MainId = g.Key, Sequence = g.Min(x => x.Sequence) })
                .ToDictionary(x => x.MainId, x => x.Sequence);
        }

        public (QcFlow?, QcFlow?) FindPreviousAndNextFlow(QcFlow flow)
        {
            List<QcFlow> flows = _dbContext.QcFlows.Where(f => f.MainId == flow.MainId).OrderBy(f => f.Sequence).ToList();

            return (flows.FirstOrDefault(f => f.Sequence < flow.Sequence), flows.FirstOrDefault(f => f.Sequence > flow.Sequence));
        }

        public QcFlow? GetFlowsByFlowId(string flowId)
        {
            return _dbContext.QcFlows.Where(f => f.FlowId == flowId).FirstOrDefault();

        }

        public List<QcFlow> GetBeforeFlows(QcFlow nowFlow)
        {
            return _dbContext.QcFlows.Where(f => f.Sequence < nowFlow.Sequence && f.CompId == nowFlow.CompId && f.MainId == nowFlow.MainId).OrderBy(f => f.Sequence).ToList();
        }

        public bool AnswerFlow(QcFlow flow, MemberAndPermissionSetting verifierMemberAndPermission, string answer, string? reason, bool isVerifiedByAgent)
        {
            string mainId = flow.MainId;
            QcValidationMain main = GetQcMainsByMainId(mainId);
            var (preFlow, nextFlow) = FindPreviousAndNextFlow(flow);
            return AnswerFlowInTransactionScope(preFlow, nextFlow, flow, main, verifierMemberAndPermission, answer, reason, isVerifiedByAgent);
        }

        


        private bool AnswerFlowInTransactionScope(QcFlow? preFlow, QcFlow? nextFlow, QcFlow currentFlow, QcValidationMain qcValidationMain, MemberAndPermissionSetting verifierMemberAndPermission, string answer, string? reason, bool isVerifiedByAgent)
        {
            WarehouseMember verifyMember = verifierMemberAndPermission.Member;
            var verifyCompId = verifierMemberAndPermission.CompanyWithUnit.CompId;
            var originVerifierName = currentFlow.ReviewUserName;
            List<WarehouseMember> ownerList = new();
            using (var scope = new TransactionScope(TransactionScopeOption.RequiresNew, TransactionScopeAsyncFlowOption.Enabled))
            {
                try
                {
                    // 更新Flow
                    currentFlow.Reason = reason;
                    if (answer != CommonConstants.PurchaseApplyStatus.BACK)
                    {

                        currentFlow.ReviewCompId = verifyCompId;
                        currentFlow.ReviewUserId = verifyMember.UserId;
                        if (isVerifiedByAgent == true)
                        {
                            currentFlow.ReviewUserName = verifyMember.DisplayName + "(代" + originVerifierName + ")";
                        }
                        else
                        {
                            currentFlow.ReviewUserName = verifyMember.DisplayName;
                        }

                    }

                    currentFlow.Answer = answer;
                    currentFlow.SubmitAt = DateTime.Now;
                    // Status 一律與 Answer 同步。
                    // 原本只有「最後一關 AGREE」才更新 Status，中間關卡簽完後 Answer=AGREE 但 Status 仍是 WAIT，
                    // 前端以 Status==WAIT 挑出待簽關卡，同一人連任兩關(組長+主任)時會挑到已簽過的那一關，
                    // 送審後被後端擋下「不能重複審核」。
                    currentFlow.Status = answer;

                    // 更新主單狀態
                    if (answer == CommonConstants.AnswerQcFlow.AGREE && nextFlow == null)
                    {
                        // 已完成所有flow 更新主單狀態
                        qcValidationMain.CurrentStatus = CommonConstants.PurchaseApplyStatus.AGREE;
                    }
                    if (answer == CommonConstants.AnswerPurchaseFlow.REJECT)
                    {
                        qcValidationMain.CurrentStatus = CommonConstants.PurchaseApplyStatus.REJECT;
                    }
                    if (answer == CommonConstants.AnswerPurchaseFlow.BACK)
                    {
                        // 退回後這一關與前一關的 Answer 都被清空，代表兩關都重新變回待簽，Status 也要回到 WAIT
                        currentFlow.Answer = "";
                        currentFlow.Status = CommonConstants.QcFlowStatus.WAIT;
                        if (preFlow != null)
                        {
                            preFlow.Status = CommonConstants.QcFlowStatus.WAIT;
                            preFlow.Answer = "";
                        }
                        else
                        {
                            qcValidationMain.CurrentStatus = CommonConstants.PurchaseApplyStatus.REJECT;
                        }
                    }

                    // 新增log
                    var newFlowLog = new QcFlowLog()
                    {
                        LogId = Guid.NewGuid().ToString(),
                        CompId = currentFlow.CompId,
                        MainId = currentFlow.MainId,
                        UserId = verifyMember.UserId,
                        UserName = isVerifiedByAgent == false ? verifyMember.DisplayName : verifyMember.DisplayName + "(代" + originVerifierName + ")",
                        Sequence = currentFlow.Sequence,
                        Action = answer,
                        Remarks = reason
                    };

                    // 不須寄信
                    //_emailService.UpdateEmailNotifyIsDoneByQcMainId(qcValidationMain.MainId);

                    _dbContext.QcFlowLogs.Add(newFlowLog);
                    _dbContext.SaveChanges();
                    scope.Complete();

                }
                catch (Exception ex)
                {
                    _logger.LogError("事務失敗[AnswerFlow]：{msg}", ex);
                    return false;
                }
            }


            if (answer == CommonConstants.AnswerPurchaseFlow.AGREE && nextFlow == null)
            {
                string title = $"品質確效單:{qcValidationMain.MainId} 需要您處理";
                string content = $"<a href={_smtpSettings.Domain}/qc_detail/{qcValidationMain.MainId}>{qcValidationMain.MainId}</a>";

                SendMailToOwner(title, content, ownerList);
            }
            if (answer == CommonConstants.AnswerPurchaseFlow.AGREE && nextFlow != null)
            {
                string title = $"採購單:{qcValidationMain.MainId} 需要您審核";
                string content = $"<a href={_smtpSettings.Domain}/qc_detail/{qcValidationMain.MainId}>{qcValidationMain.MainId}</a>";

                using (var scope = new TransactionScope(TransactionScopeOption.RequiresNew, TransactionScopeAsyncFlowOption.Enabled))
                {
                    title = "品質確效單需要審核";
                    var purchaseNumber = qcValidationMain.MainId;
                    var receiver = _memberService.GetMembersByUserId(nextFlow.ReviewUserId);
                    EmailNotify emailNotify = new EmailNotify()
                    {
                        Title = title,
                        Content = content,
                        UserId = receiver.UserId,
                        Email = receiver.Email,
                        PurchaseNumber = purchaseNumber,
                        Type = CommonConstants.EmailNotifyType.PURCHASE
                    };
                    // 不須寄信
                    //_emailService.AddEmailNotify(emailNotify);
                    _dbContext.SaveChanges();
                    scope.Complete();
                }

            }

            if (answer == CommonConstants.AnswerPurchaseFlow.BACK)
            {
                if (preFlow != null)
                {
                    string title = $"採購單:{qcValidationMain.MainId} 需要您審核";
                    string content = $"<a href={_smtpSettings.Domain}/qc_detail/{qcValidationMain.MainId}>{qcValidationMain.MainId}</a>";

                    using (var scope = new TransactionScope(TransactionScopeOption.RequiresNew, TransactionScopeAsyncFlowOption.Enabled))
                    {
                        title = "以下品質確效需要審核";
                        var purchaseNumber = qcValidationMain.MainId;
                        var receiver = _memberService.GetMembersByUserId(preFlow.ReviewUserId);
                        EmailNotify emailNotify = new EmailNotify()
                        {
                            Title = title,
                            Content = content,
                            UserId = receiver.UserId,
                            Email = receiver.Email,
                            PurchaseNumber = purchaseNumber,
                            Type = CommonConstants.EmailNotifyType.PURCHASE
                        };
                        // 不須寄信
                        //_emailService.AddEmailNotify(emailNotify);
                        _dbContext.SaveChanges();
                        scope.Complete();
                    }
                }
                else
                {

                }
            }
            return true;

        }



        private async Task SendMailToOwner(String title, String content, List<WarehouseMember> ownerList)
        {
            // 不須寄信
            //ownerList.ForEach(async r =>
            //{
            //    if (!string.IsNullOrEmpty(r.Email))
            //    {
            //        await _emailService.SendAsync(title, content, r.Email);
            //        _logger.LogInformation("[寄信]標題:{title},收件者:{email}", title, r.Email);
            //    }
            //});

        }


        public List<QcValidationMain?> GetLastQcValidationMainsByProductIdList(List<string> productIdList)
        {
            var sw = Stopwatch.StartNew();
            var result = _dbContext.QcValidationMains
                .Where(m => productIdList.Contains(m.ProductId))
                .AsEnumerable() // Switch to client-side evaluation
                .GroupBy(m => m.ProductId)
                .Select(g => g.OrderByDescending(m => m.CreatedAt).FirstOrDefault())
                .ToList();
            sw.Stop();
            _logger.LogInformation("[QcService.GetLastQcValidationMainsByProductIdList] elapsed: {ms}ms, count: {count}", sw.ElapsedMilliseconds, result.Count);
            return result;
        }
    }
}
