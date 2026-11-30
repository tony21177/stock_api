# 修改品質確效單 API

審核中的品質確效單（待審核／組長審核中／主任審核中）可修改驗收紀錄表內容。

- **URL**：`POST /api/Qc/qcValidation/update`
- **Header**：`Authorization: Bearer {token}`、`Content-Type: application/json`

## 規則

| 項目 | 說明 |
|---|---|
| 可修改的單據 | `currentStatus = APPLY`（審核中）。已完成（AGREE）或已駁回（REJECT）不可修改 |
| 可修改的人 | 原測試者、該單簽核組別的同組人員、組長關卡的簽核人 |
| 更新方式 | **部分更新**：沒送（或送 `null`）的欄位不更動，有送值才更新 |
| 清空欄位 | 送空字串 `""` |
| 修改紀錄 | 有實際異動時寫入一筆審核紀錄（見下方「修改紀錄」） |

批號、批次、品項、入庫允收者等入庫帶來的欄位**不可**由此 API 修改。

## Request

除了 `mainId` 以外全部選填。

### 主檔欄位

| 欄位 | 型別 | 必填 | 說明 |
|---|---|---|---|
| `mainId` | string | ✔ | 品質確效單 ID |
| `validationType` | string | | 驗收類型 |
| `validationMethod` | string | | 檢驗屬性 |
| `validationItemName` | string | | 檢驗項目名稱 |
| `comment` | string | | 新舊批號比對的備註說明 |
| `concentrationComment` | string | | 品管驗收的備註說明 |
| `finalResult` | string | | 結果統整（不限制值） |
| `newLotNumberTestResult` | string | | 新批號驗收狀況：`EXECUTED`、`YES`、`NO` |
| `newLotNumberTestCode` | string | | 對應紀錄編號 |
| `newLotNumberTestDocumentId` | string | | 文管登錄編號版次 |
| `preTestResult` | string | | 前次入庫情況：`PASS`、`FAIL`、`YES` |
| `preTestBarCode` | string | | 前次入庫條碼編號 |
| `preTestId` | string | | 退貨對應紀錄編號 |
| `summaryRemarks` | string | | 備註 |
| `tester` | string | | 測試者 |
| `testingDate` | string | | 測試日期 |
| `teamLeader` | string | | 組長 |
| `details` | array | | 新舊批號比對明細，見下表 |
| `acceptanceDetails` | array | | 品管驗收明細，見下表 |
| `attachmentIds` | string[] | | 要**新增**綁定的附件 ID |
| `deleteAttachmentIds` | string[] | | 要**移除**的附件 ID |

### `details[]`（新舊批號比對：檢體一～三）

以 `itemNumber` 對應既有明細，只需送要修改的那幾筆與那幾個欄位。該 `itemNumber` 不存在時會新增一筆。

| 欄位 | 型別 | 必填 | 說明 |
|---|---|---|---|
| `itemNumber` | int | ✔ | 檢體序號，同一次請求內不可重複 |
| `newLotResult` | string | | 新批號結果 |
| `oldLotResult` | string | | 舊批號結果 |
| `acceptableRange` | string | | 允收差距 |
| `validationResult` | string | | 驗收結果 |

定量差距（`quantityDiff`）不需要送：修改新／舊批號結果時後端會自動重算（兩者皆為數字時為「新 − 舊」，否則為 `null`）。

### `acceptanceDetails[]`（品管驗收：濃度一～三）

對應方式同 `details[]`。

| 欄位 | 型別 | 必填 | 說明 |
|---|---|---|---|
| `itemNumber` | int | ✔ | 濃度序號，同一次請求內不可重複 |
| `newLotResult` | string | | 新批號結果 |
| `acceptRange` | string | | 品管允收範圍 |
| `validationResult` | string | | 驗收結果 |

### 附件

- **新增**：先呼叫既有的 `POST /api/Qc/attachment/upload` 取得 `attId`，再放進 `attachmentIds`。限本人上傳、尚未綁定其他單據的附件。
- **移除**：把單據上既有附件的 `attId` 放進 `deleteAttachmentIds`。附件必須屬於這張單。
- 已綁定單據的附件**不要**用 `DELETE /api/Qc/attachment/{attId}` 刪除，那支只能刪尚未送出的附件。

### 範例

只改結果統整、檢體一的新批號結果、濃度二的允收範圍，並換一個附件：

```json
{
  "mainId": "3f2a9c1e-0b7d-4e55-9a51-2d6c8f1b7e10",
  "finalResult": "PASS",
  "details": [
    { "itemNumber": 1, "newLotResult": "12.5" }
  ],
  "acceptanceDetails": [
    { "itemNumber": 2, "acceptRange": "10-20" }
  ],
  "attachmentIds": ["c1d2e3f4-aaaa-bbbb-cccc-000000000001"],
  "deleteAttachmentIds": ["c1d2e3f4-aaaa-bbbb-cccc-000000000002"]
}
```

## Response

成功（HTTP 200）：

```json
{ "result": true, "message": null, "data": null, "totalPages": 0 }
```

送出的值都與原值相同時也會回成功，但不會寫修改紀錄。

### 失敗

請以 `result` 判斷成功與否，不要只看 HTTP 狀態碼。

| HTTP | `message` | 原因 |
|---|---|---|
| 400 | （ASP.NET 內建格式，見下方） | 沒送 `mainId` |
| 400 | `newLotNumberTestResult必須為EXECUTED,YES,NO` | 列舉值不合法（`preTestResult` 同理） |
| 400 | `details的itemNumber不可重複` | 同一次請求的 `itemNumber` 重複（`acceptanceDetails` 同理） |
| 400 | `品質確效單不存在` | `mainId` 查無單據 |
| 400 | `沒有權限` | 非同公司，或不是測試者／同組人員／組長 |
| 400 | `品質確效單已結束審核，無法修改` | 單據已完成或已駁回 |
| 200 | `要移除的附件不存在或不屬於此品質確效單` | `deleteAttachmentIds` 有不屬於這張單的附件 |
| 200 | `附件不存在或已被使用，請重新上傳附件` | `attachmentIds` 有非本人上傳或已綁定的附件 |

沒送 `mainId` 時由框架在進入 API 前擋下，回的不是 `result`／`message` 格式：

```json
{ "status": 400, "title": "One or more validation errors occurred.", "errors": { "MainId": ["The MainId field is required."] } }
```

失敗時整筆不會更新（同一交易）。

## 修改紀錄

修改成功且有實際異動時，會在該單的審核紀錄新增一筆，從既有的查詢 API（`mainWithDetail/list`、`flows/my`、`flows/my/leader`、`flows/my/director`）的 `flowLogs` 取得：

```json
{
  "action": "MODIFY",
  "userId": "修改者 ID",
  "userName": "修改者名稱",
  "sequence": 1,
  "remarks": "修改：finalResult、details[1].newLotResult、acceptanceDetails[2].acceptRange、移除附件(舊報告.pdf)、新增附件(新報告.pdf)"
}
```

- `action` 新增了 `MODIFY` 這個值（原本只有 `AGREE`／`REJECT`／`BACK`），顯示審核紀錄的畫面需要處理。
- `sequence` 是修改當下待簽的關卡（1 = 組長、2 = 主任）。
- `remarks` 只列出異動的欄位名稱，不含修改前後的值；超過 300 字會截斷並以 `...` 結尾。

## 修改後取得最新資料

沿用既有 API，回傳內容已包含明細、允收明細與附件：

```
POST /api/Qc/mainWithDetail/list
{ "mainId": "..." }
```
