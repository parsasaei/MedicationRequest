using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using System.Text;
using System.Web.Mvc;
using AMAR.Application.Contract.General.DTO;
using AMAR.Application.Contract.General.IService;
using AMAR.Application.Contract.HR.DTO;
using AMAR.Application.Contract.HR.IService;
using AMAR.Application.General.Service;
using AMAR.Application.HR.Service;
using AMAR.DataAccess.EF.Repository.General;
using AMAR.DataAccess.EF.Repository.HR;
using AMARPRJ.Class;

namespace AMARPRJ.Controllers
{
    
    [Authorize]
    public class MedicationRequestController : Controller
    {
        private readonly IMedicationRequestService _medicationService;
        private readonly IPersonService _personService;

        // پیش‌فرض شناسه فیلدهای فرآیند جهت درج/الحاق اطلاعات
        private const int DEFAULT_ISSUE_WF_FIELD_ID = 34048;     // شناسه فیلد فرآیند برای حواله انبار
        private const int DEFAULT_DELIVERY_WF_FIELD_ID = 34049;  // شناسه فیلد فرآیند برای تحویل دبیرخانه

        // دسترسی‌های سیستم
        public const string ACCESS_MAIN = "MedicationRequest";
        public const string ACCESS_WAREHOUSE = "MedicationRequest_Warehouse";
        public const string ACCESS_SECRETARIAT = "MedicationRequest_Secretariat";

        public MedicationRequestController()
        {
            var repo = new MedicationRequestRepository();
            _medicationService = new MedicationRequestService(repo);
            _personService = new PersonService(new PersonRepository());
        }

        public MedicationRequestController(IMedicationRequestService medicationService)
            : this(medicationService, null)
        {
        }

        public MedicationRequestController(IMedicationRequestService medicationService, IPersonService personService)
        {
            _medicationService = medicationService;
            _personService = personService ?? new PersonService(new PersonRepository());
        }

        // =========================================================================
        // متدهای بررسی دسترسی متمرکز (Access Control Helpers)
        // =========================================================================
        /// <summary>
        /// بررسی متمرکز دسترسی کاربر به بخش‌های مختلف ماژول دارو
        /// </summary>
        public static bool CheckUserAccess(string accessName, string userName = null)
        {
            if (string.IsNullOrEmpty(userName))
            {
                if (System.Web.HttpContext.Current != null &&
                    System.Web.HttpContext.Current.User != null &&
                    System.Web.HttpContext.Current.User.Identity != null)
                {
                    userName = System.Web.HttpContext.Current.User.Identity.Name;
                }
            }

            if (string.IsNullOrEmpty(userName))
                return false;

            return new General().CheckAccess(userName, accessName);
        }

        /// <summary>
        /// دسترسی به کارتابل انباردار و آرشیو حواله
        /// </summary>
        public static bool CanAccessWarehouse(string userName = null)
        {
            return CheckUserAccess(ACCESS_WAREHOUSE, userName);
        }

        /// <summary>
        /// دسترسی به کارتابل دبیرخانه
        /// </summary>
        public static bool CanAccessSecretariat(string userName = null)
        {
            return CheckUserAccess(ACCESS_SECRETARIAT, userName);
        }

        // =========================================================================
        // صفحه اصلی / داشبورد و هدایت بر اساس دسترسی
        // =========================================================================
        public ActionResult Index()
        {
            bool hasWarehouse = CheckUserAccess(ACCESS_WAREHOUSE);
            bool hasSecretariat = CheckUserAccess(ACCESS_SECRETARIAT);
            bool hasMain = CheckUserAccess(ACCESS_MAIN);

            if (!hasMain && !hasWarehouse && !hasSecretariat)
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_MAIN });
            }

            // اگر کاربر همزمان به هر دو کارتابل دسترسی دارد، داشبورد انتخاب کارتابل نمایش داده شود
            if (hasWarehouse && hasSecretariat)
            {
                ViewBag.HasWarehouse = true;
                ViewBag.HasSecretariat = true;
                return View();
            }

            // اگر کاربر صرفاً دسترسی انباردار دارد، مستقیماً هدایت شود
            if (hasWarehouse)
            {
                return RedirectToAction("Warehouse");
            }

            // اگر کاربر صرفاً دسترسی دبیرخانه دارد، مستقیماً هدایت شود
            if (hasSecretariat)
            {
                return RedirectToAction("Secretariat");
            }

            return View();
        }

        // =========================================================================
        // بخش انباردار (Warehouse)
        // =========================================================================
        public ActionResult Warehouse(Guid? snapshotId = null)
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE))
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            // دریافت لیست تجمیعی به ازای هر دارو (چند درخواست وجود دارد)
            var summary = _medicationService.GetPendingMedicationSummary();
            ViewBag.MedicationSummary = summary;

            // دریافت لیست رکوردهای اسنپ‌شات شده برای تیک زدن و صدور حواله
            var snapshottedItems = _medicationService.GetSnapshottedRequests(snapshotId);
            ViewBag.ActiveSnapshotId = snapshotId ?? (snapshottedItems.Any() ? snapshottedItems.FirstOrDefault().SnapshotId : (Guid?)null);
            ViewBag.DefaultWFFieldId = DEFAULT_ISSUE_WF_FIELD_ID;

            return View(snapshottedItems);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult TakeSnapshot(List<int> selectedProductIds)
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE))
            {
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = "شما دسترسی لازم به کارتابل انباردار را ندارید." });

                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            if (selectedProductIds == null || !selectedProductIds.Any())
            {
                var warnMsg = "لطفاً حداقل یک قلم دارو را برای ثبت حواله لحظه‌ای انتخاب نمایید.";
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "warning", message = warnMsg });

                TempData["WarningMessage"] = warnMsg;
                return RedirectToAction("Warehouse");
            }

            try
            {
                var snapshotId = _medicationService.TakeWarehouseSnapshot(User.Identity.Name, selectedProductIds);
                if (snapshotId == Guid.Empty)
                {
                    var warnMsg = "هیچ درخواستی در وضعیت در انتظار برای داروهای انتخابی یافت نشد.";
                    if (Request.IsAjaxRequest())
                        return Json(new { success = false, messageType = "warning", message = warnMsg });

                    TempData["WarningMessage"] = warnMsg;
                    return RedirectToAction("Warehouse");
                }

                var okMsg = $"حواله لحظه‌ای برای {selectedProductIds.Count} قلم داروی انتخابی با موفقیت ثبت شد و آماده صدور حواله می‌باشد.";
                if (Request.IsAjaxRequest())
                    return Json(new { success = true, messageType = "success", message = okMsg, activeSnapshotId = snapshotId.ToString() });

                TempData["SuccessMessage"] = okMsg;
                return RedirectToAction("Warehouse", new { snapshotId });
            }
            catch (Exception ex)
            {
                var errMsg = "خطا در ثبت حواله لحظه‌ای: " + ex.Message;
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = errMsg });

                TempData["ErrorMessage"] = errMsg;
                return RedirectToAction("Warehouse");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult RevertSnapshot(List<int> selectedProductIds, Guid? activeSnapshotId)
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE))
            {
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = "شما دسترسی لازم به کارتابل انباردار را ندارید." });

                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            if (selectedProductIds == null || !selectedProductIds.Any())
            {
                var errMsg = "لطفاً حداقل یک گروه دارویی را برای بازگرداندن به صف انتظار انتخاب فرمایید.";
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = errMsg });

                TempData["ErrorMessage"] = errMsg;
                return RedirectToAction("Warehouse");
            }

            try
            {
                _medicationService.RevertSnapshot(activeSnapshotId, selectedProductIds);
                var okMsg = $"تعداد {selectedProductIds.Count} گروه دارویی از حواله لحظه‌ای لغو شده و به صف انتظار بازگشتند.";
                if (Request.IsAjaxRequest())
                    return Json(new { success = true, messageType = "success", message = okMsg });

                TempData["SuccessMessage"] = okMsg;
            }
            catch (Exception ex)
            {
                var errMsg = "خطا در بازگرداندن اقلام به صف انتظار: " + ex.Message;
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = errMsg });

                TempData["ErrorMessage"] = errMsg;
            }

            return RedirectToAction("Warehouse");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult IssueRemittance(List<int> selectedProductIds, List<int> selectedMedicationRequestIds, List<int> selectedUniqIds, Guid? activeSnapshotId, int? wfFieldId)
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE))
            {
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = "شما دسترسی لازم به کارتابل انباردار را ندارید." });

                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            var targetRequestIds = (selectedMedicationRequestIds != null && selectedMedicationRequestIds.Any())
                ? selectedMedicationRequestIds
                : selectedUniqIds;

            bool hasSelectedProducts = selectedProductIds != null && selectedProductIds.Any();
            bool hasSelectedRequests = targetRequestIds != null && targetRequestIds.Any();
            int targetFieldId = wfFieldId ?? DEFAULT_ISSUE_WF_FIELD_ID;

            try
            {
                if (!hasSelectedProducts && !hasSelectedRequests)
                {
                    _medicationService.IssueWarehouseRemittance(null, null, activeSnapshotId, User.Identity.Name, targetFieldId);
                    var warnMsg = "چون هیچ دارویی انتخاب نشد، تمام اقلام این حواله لحظه‌ای لغو شده و به صف انتظار (Status = 0) بازگردانده شدند.";
                    if (Request.IsAjaxRequest())
                        return Json(new { success = true, messageType = "warning", message = warnMsg });

                    TempData["WarningMessage"] = warnMsg;
                    return RedirectToAction("Warehouse");
                }

                _medicationService.IssueWarehouseRemittance(targetRequestIds, selectedProductIds, activeSnapshotId, User.Identity.Name, targetFieldId);

                var okMsg = "حواله انبار برای داروهای انتخابی با موفقیت صادر شد و سایر اقلام تیک‌نخورده به صف انتظار (Status = 0) بازگشتند.";
                if (Request.IsAjaxRequest())
                    return Json(new { success = true, messageType = "success", message = okMsg });

                TempData["SuccessMessage"] = okMsg;
            }
            catch (Exception ex)
            {
                var errMsg = "خطا در صدور حواله انبار: " + ex.Message;
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = errMsg });

                TempData["ErrorMessage"] = errMsg;
            }

            return RedirectToAction("Warehouse");
        }

        /// <summary>
        /// خروجی اکسل داروهای تایید شده توسط پزشک (صف انتظار انبار) در دو شیت تجمیعی و جزئیات
        /// </summary>
        public ActionResult ExportPendingMedicationsToExcel()
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE))
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            var summary = _medicationService.GetPendingMedicationSummary();
            var details = _medicationService.GetPendingRequests();

            var sheets = new List<string>();

            // شیت ۱: تجمیعی داروهای تایید شده توسط پزشک
            var summaryHeaders = new[] { "ردیف", "کد رایورز", "نام دارو", "تعداد درخواست", "مجموع تعداد (عدد)" };
            var summaryWidths = new[] { 45, 95, 220, 95, 110 };
            var summaryRows = new List<object[]>();
            int idx = 1;
            foreach (var item in summary)
            {
                summaryRows.Add(new object[] { idx++, item.RayvarzId, item.ProductName, item.TotalRequests, item.TotalQty });
            }
            var summaryTotals = new object[] { "", "", "جمع کل", summary.Sum(x => x.TotalRequests), summary.Sum(x => x.TotalQty) };
            sheets.Add(BuildExcelWorksheet("تجمیعی تایید پزشک", "گزارش تجمیعی داروهای تایید شده توسط پزشک (در صف انتظار انبار)", summaryHeaders, summaryWidths, summaryRows, summaryTotals));

            // شیت ۲: جزئیات داروهای تایید شده توسط پزشک
            var detailHeaders = new[] { "ردیف", "کد پرسنلی", "نام و نام خانوادگی", "شماره فرآیند", "کد رایورز", "نام دارو", "تعداد", "محل تحویل", "سال", "فصل" };
            var detailWidths = new[] { 45, 85, 160, 85, 90, 200, 65, 130, 60, 75 };
            var detailRows = new List<object[]>();
            idx = 1;
            foreach (var item in details)
            {
                detailRows.Add(new object[]
                {
                    idx++,
                    item.PersonelCode.HasValue ? item.PersonelCode.Value.ToString() : "-",
                    string.IsNullOrWhiteSpace(item.FullName) ? "نامشخص" : item.FullName,
                    item.WorkFlowHdrId,
                    item.RayvarzId,
                    item.productName,
                    item.Qty,
                    string.IsNullOrWhiteSpace(item.DeliveryLocation) ? "دبیرخانه مرکزی" : item.DeliveryLocation,
                    item.ShYear.HasValue ? item.ShYear.Value.ToString() : "-",
                    string.IsNullOrWhiteSpace(item.ShSeason) ? "-" : item.ShSeason
                });
            }
            var detailTotals = new object[] { "", "", "جمع کل اقلام", details.Count, "", "", details.Sum(x => x.Qty), "", "", "" };
            sheets.Add(BuildExcelWorksheet("جزئیات تایید پزشک", "گزارش جزئیات داروهای تایید شده توسط پزشک به تفکیک پرسنل", detailHeaders, detailWidths, detailRows, detailTotals));

            var bytes = BuildExcelWorkbookBytes(sheets);
            var fileName = $"DoctorApprovedMedications_{DateTime.Now:yyyyMMdd_HHmm}.xls";
            return File(bytes, "application/vnd.ms-excel", fileName);
        }

        /// <summary>
        /// خروجی اکسل حواله لحظه‌ای انبار پیش از تایید و کشیدن حواله (در دو شیت تجمیعی و جزئیات)
        /// </summary>
        public ActionResult ExportSnapshotToExcel(Guid? snapshotId = null)
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE))
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            var snapshotItems = _medicationService.GetSnapshottedRequests(snapshotId);

            var groupedSummary = snapshotItems
                .GroupBy(x => new { x.ProductId, x.RayvarzId, x.productName })
                .Select(g => new
                {
                    g.Key.RayvarzId,
                    ProductName = g.Key.productName,
                    TotalRequests = g.Count(),
                    TotalQty = g.Sum(x => x.Qty)
                })
                .OrderBy(x => x.ProductName)
                .ToList();

            var sheets = new List<string>();

            // شیت ۱: تجمیعی حواله لحظه‌ای
            var summaryHeaders = new[] { "ردیف", "کد رایورز", "نام دارو", "تعداد درخواست", "مجموع تعداد (عدد)" };
            var summaryWidths = new[] { 45, 95, 220, 95, 110 };
            var summaryRows = new List<object[]>();
            int idx = 1;
            foreach (var item in groupedSummary)
            {
                summaryRows.Add(new object[] { idx++, item.RayvarzId, item.ProductName, item.TotalRequests, item.TotalQty });
            }
            var summaryTotals = new object[] { "", "", "جمع کل", groupedSummary.Sum(x => x.TotalRequests), groupedSummary.Sum(x => x.TotalQty) };
            sheets.Add(BuildExcelWorksheet("تجمیعی حواله لحظه‌ای", "گزارش تجمیعی حواله لحظه‌ای انبار (پیش از تایید و صدور حواله)", summaryHeaders, summaryWidths, summaryRows, summaryTotals));

            // شیت ۲: جزئیات پرسنلی حواله لحظه‌ای
            var detailHeaders = new[] { "ردیف", "کد پرسنلی", "نام و نام خانوادگی", "شماره فرآیند", "کد رایورز", "نام دارو", "تعداد", "محل تحویل", "تاریخ ثبت حواله لحظه‌ای" };
            var detailWidths = new[] { 45, 85, 160, 85, 90, 200, 65, 130, 125 };
            var detailRows = new List<object[]>();
            idx = 1;
            foreach (var item in snapshotItems.OrderBy(x => x.productName).ThenBy(x => x.FullName))
            {
                detailRows.Add(new object[]
                {
                    idx++,
                    item.PersonelCode.HasValue ? item.PersonelCode.Value.ToString() : "-",
                    string.IsNullOrWhiteSpace(item.FullName) ? "نامشخص" : item.FullName,
                    item.WorkFlowHdrId,
                    item.RayvarzId,
                    item.productName,
                    item.Qty,
                    string.IsNullOrWhiteSpace(item.DeliveryLocation) ? "دبیرخانه مرکزی" : item.DeliveryLocation,
                    item.SnapshotDateShamsi ?? "-"
                });
            }
            var detailTotals = new object[] { "", "", "جمع کل اقلام", snapshotItems.Count, "", "", snapshotItems.Sum(x => x.Qty), "", "" };
            sheets.Add(BuildExcelWorksheet("جزئیات حواله لحظه‌ای", "گزارش جزئیات حواله لحظه‌ای انبار به تفکیک پرسنل (پیش از صدور حواله)", detailHeaders, detailWidths, detailRows, detailTotals));

            var bytes = BuildExcelWorkbookBytes(sheets);
            var fileName = $"InstantRemittance_Preview_{DateTime.Now:yyyyMMdd_HHmm}.xls";
            return File(bytes, "application/vnd.ms-excel", fileName);
        }

        // =========================================================================
        // بخش آرشیو حواله‌ها، لیست بسته‌بندی دارو و خروجی اکسل
        // =========================================================================
        public ActionResult RemittanceArchive(Guid? batchId = null)
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE) && !CheckUserAccess(ACCESS_SECRETARIAT))
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            var batches = _medicationService.GetRemittanceBatches();
            ViewBag.Batches = batches;

            var targetBatchId = batchId ?? batches.FirstOrDefault()?.RemittanceBatchId;
            ViewBag.SelectedBatchId = targetBatchId;

            var packagingSlips = _medicationService.GetPackagingSlip(targetBatchId);
            return View(packagingSlips);
        }

        public ActionResult ExportPackagingToExcel(Guid? batchId = null)
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE) && !CheckUserAccess(ACCESS_SECRETARIAT))
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            var slips = _medicationService.GetPackagingSlip(batchId);
            var batchNo = slips.FirstOrDefault()?.RemittanceNumber ?? "All";

            var sb = new System.Text.StringBuilder();
            sb.Append("<html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:x='urn:schemas-microsoft-com:office:excel' xmlns='http://www.w3.org/TR/REC-html40'>");
            sb.Append("<head><meta http-equiv='Content-Type' content='text/html; charset=utf-8' />");
            sb.Append("<!--[if gte mso 9]><xml><x:ExcelWorkbook><x:ExcelWorksheets><x:ExcelWorksheet><x:Name>PackagingSlip</x:Name><x:WorksheetOptions><x:DisplayRightToLeft/></x:WorksheetOptions></x:ExcelWorksheet></x:ExcelWorksheets></x:ExcelWorkbook></xml><![endif]-->");
            sb.Append("<style>th { background-color: #2563eb; color: #ffffff; font-weight: bold; } td, th { border: 1px solid #cbd5e1; padding: 6px 12px; font-family: Tahoma, Arial; font-size: 11pt; text-align: center; } .text-right { text-align: right; } </style>");
            sb.Append("</head><body dir='rtl'>");
            sb.Append("<h3 style='text-align:center;'>لیست تفکیکی بسته‌بندی و تحویل داروی پرسنل (حواله: " + batchNo + ")</h3>");
            sb.Append("<table border='1' cellspacing='0' cellpadding='4' dir='rtl'>");
            sb.Append("<thead><tr>");
            sb.Append("<th>ردیف</th>");
            sb.Append("<th>کد پرسنلی</th>");
            sb.Append("<th>نام و نام خانوادگی</th>");
            sb.Append("<th>شماره فرآیند</th>");
            sb.Append("<th>محل تحویل (DeliveryLocation)</th>");
            sb.Append("<th>داروهای تجمیعی جهت بسته‌بندی</th>");
            sb.Append("<th>تعداد کل اقلام</th>");
            sb.Append("<th>شماره حواله</th>");
            sb.Append("<th>تاریخ حواله</th>");
            sb.Append("<th>صادرکننده</th>");
            sb.Append("</tr></thead><tbody>");

            int index = 1;
            foreach (var item in slips)
            {
                sb.Append("<tr>");
                sb.Append($"<td>{index++}</td>");
                sb.Append($"<td>{item.PersonelCode}</td>");
                sb.Append($"<td class='text-right'><strong>{item.PersonFullName}</strong></td>");
                sb.Append($"<td>{item.WorkFlowHdrId}</td>");
                sb.Append($"<td><strong>{item.DeliveryLocation}</strong></td>");
                sb.Append($"<td class='text-right'>{item.MedicationsSummary}</td>");
                sb.Append($"<td>{item.TotalItemsCount}</td>");
                sb.Append($"<td>{item.RemittanceNumber}</td>");
                sb.Append($"<td>{item.IssuedDateShamsi}</td>");
                sb.Append($"<td>{item.IssuedBy}</td>");
                sb.Append("</tr>");
            }

            sb.Append("</tbody></table></body></html>");

            var fileName = $"MedicationPackaging_{batchNo}_{DateTime.Now:yyyyMMdd}.xls";
            return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "application/vnd.ms-excel", fileName);
        }

        public ActionResult PrintPackagingLabels(Guid? batchId = null)
        {
            if (!CheckUserAccess(ACCESS_WAREHOUSE) && !CheckUserAccess(ACCESS_SECRETARIAT))
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_WAREHOUSE });
            }

            Response.ContentType = "text/html; charset=utf-8";
            Response.Charset = "utf-8";
            Response.HeaderEncoding = System.Text.Encoding.UTF8;
            Response.ContentEncoding = System.Text.Encoding.UTF8;

            var slips = _medicationService.GetPackagingSlip(batchId);
            return View(slips);
        }

        // =========================================================================
        // بخش دبیرخانه (Secretariat)
        // =========================================================================
        public ActionResult Secretariat(SecretariatSearchFilterDTO filter)
        {
            if (!CheckUserAccess(ACCESS_SECRETARIAT))
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_SECRETARIAT });
            }

            filter = filter ?? new SecretariatSearchFilterDTO();

            // آمار کلی اقلام آماده تحویل جهت کارت‌های آماری بالای صفحه
            var allIssued = _medicationService.GetSecretariatRequests(new SecretariatSearchFilterDTO { DeliveryLocation = filter.DeliveryLocation });
            ViewBag.TotalIssuedCount = allIssued.Count;
            ViewBag.TotalIssuedPersonsCount = allIssued.Select(x => x.PersonId).Distinct().Count();

            bool hasPersonFilter = (filter.PersonId.HasValue && filter.PersonId.Value > 0) ||
                                   filter.PersonelCode.HasValue ||
                                   !string.IsNullOrWhiteSpace(filter.FullName);

            // لیست داروهای آماده تحویل فقط پس از انتخاب/فیلتر پرسنل نمایش داده می‌شود
            var issuedList = hasPersonFilter
                ? _medicationService.GetSecretariatRequests(filter)
                : new List<MedicationRequestDTO>();

            var deliveredList = _medicationService.GetDeliveredRequests(filter);

            // تعیین مشخصات پرسنل انتخاب شده جهت پیش‌فرض فیلد «تحویل به» در مودال
            int? selectedPersonId = filter.PersonId;
            string selectedPersonDisplay = string.Empty;

            if (selectedPersonId.HasValue && selectedPersonId.Value > 0)
            {
                var personDto = _personService.GetPersonById(selectedPersonId.Value);
                if (personDto != null)
                {
                    var fullName = !string.IsNullOrWhiteSpace(personDto.FullName)
                        ? personDto.FullName.Trim()
                        : $"{personDto.FirstName} {personDto.LastName}".Trim();
                    var codeStr = Convert.ToString(personDto.PersonelCode) ?? string.Empty;
                    int parsedCode;
                    selectedPersonDisplay = (int.TryParse(codeStr, out parsedCode) && parsedCode > 0 ? parsedCode + " - " : "") + fullName;
                }
            }
            else if (issuedList.Any())
            {
                var first = issuedList.First();
                selectedPersonId = first.PersonId;
                selectedPersonDisplay = (first.PersonelCode.HasValue ? first.PersonelCode.Value + " - " : "") + (first.FullName ?? string.Empty);
            }

            // استخراج سال‌های موجود جهت فیلتر خروجی اکسل فصلی
            var allDeliveredForSeasons = _medicationService.GetDeliveredRequestsForSeasonalExport();
            var availableYears = allDeliveredForSeasons
                .Where(x => x.ShYear.HasValue && x.ShYear.Value > 0)
                .Select(x => x.ShYear.Value)
                .Distinct()
                .OrderByDescending(x => x)
                .ToList();

            // بارگذاری لیست کل پرسنل در لود اولیه صفحه جهت فیلتر سریع سمت کلاینت (بدون درخواست مجدد به سرور)
            if (!Request.IsAjaxRequest())
            {
                var allPersons = (_personService.GetAllPerson() ?? new List<PersonDTO>())
                    .Select(p =>
                    {
                        var fullName = !string.IsNullOrWhiteSpace(p.FullName)
                            ? p.FullName.Trim()
                            : $"{p.FirstName} {p.LastName}".Trim();
                        var codeStr = Convert.ToString(p.PersonelCode) ?? string.Empty;
                        int parsedCode;
                        int? personelCode = int.TryParse(codeStr, out parsedCode) && parsedCode > 0 ? parsedCode : (int?)null;
                        var safeName = string.IsNullOrWhiteSpace(fullName) ? "نامشخص" : fullName;

                        return new
                        {
                            id = p.PersonId,
                            code = personelCode.HasValue ? personelCode.Value.ToString() : string.Empty,
                            name = safeName,
                            text = (personelCode.HasValue ? personelCode.Value + " - " : string.Empty) + safeName
                        };
                    })
                    .OrderBy(x => x.name)
                    .ToList();

                var serializer = new System.Web.Script.Serialization.JavaScriptSerializer
                {
                    MaxJsonLength = int.MaxValue
                };
                ViewBag.AllPersonsJson = serializer.Serialize(allPersons);
            }

            ViewBag.Locations = _medicationService.GetDeliveryLocations();
            ViewBag.Filter = filter;
            ViewBag.HasPersonFilter = hasPersonFilter;
            ViewBag.SelectedPersonId = selectedPersonId;
            ViewBag.SelectedPersonDisplay = selectedPersonDisplay;
            ViewBag.DefaultWFFieldId = DEFAULT_DELIVERY_WF_FIELD_ID;
            ViewBag.DeliveredList = deliveredList;
            ViewBag.AvailableYears = availableYears;

            return View(issuedList);
        }

        /// <summary>
        /// جستجوی پرسنل تحویل‌گیرنده از طریق PersonService جهت انتخاب در کارتابل دبیرخانه (بدون Postback)
        /// </summary>
        [HttpGet]
        public ActionResult SearchPersons(string term = "")
        {
            if (!CheckUserAccess(ACCESS_SECRETARIAT))
            {
                return Json(new { success = false, items = new object[0] }, JsonRequestBehavior.AllowGet);
            }

            try
            {
                var persons = _personService.GetAllPerson() ?? new List<PersonDTO>();
                var queryText = (term ?? string.Empty).Trim();

                var mapped = persons.Select(p =>
                {
                    var fullName = !string.IsNullOrWhiteSpace(p.FullName)
                        ? p.FullName.Trim()
                        : $"{p.FirstName} {p.LastName}".Trim();
                    var codeStr = Convert.ToString(p.PersonelCode) ?? string.Empty;
                    int parsedCode;
                    int? personelCode = int.TryParse(codeStr, out parsedCode) && parsedCode > 0 ? parsedCode : (int?)null;

                    return new
                    {
                        id = p.PersonId,
                        personelCode,
                        personelCodeText = personelCode.HasValue ? personelCode.Value.ToString() : "",
                        fullName = string.IsNullOrWhiteSpace(fullName) ? "نامشخص" : fullName,
                        displayText = (personelCode.HasValue ? personelCode.Value + " - " : "") + (string.IsNullOrWhiteSpace(fullName) ? "نامشخص" : fullName)
                    };
                });

                if (!string.IsNullOrWhiteSpace(queryText))
                {
                    mapped = mapped.Where(x =>
                        x.fullName.IndexOf(queryText, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        x.personelCodeText.IndexOf(queryText, StringComparison.OrdinalIgnoreCase) >= 0);
                }

                var results = mapped
                    .OrderBy(x => x.fullName)
                    .Take(30)
                    .ToList();

                return Json(new { success = true, items = results }, JsonRequestBehavior.AllowGet);
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message, items = new object[0] }, JsonRequestBehavior.AllowGet);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult DeliverMedications(List<int> selectedMedicationRequestIds, List<int> selectedUniqIds, int? wfFieldId, int? receiverPersonId)
        {
            if (!CheckUserAccess(ACCESS_SECRETARIAT))
            {
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = "شما دسترسی لازم به کارتابل دبیرخانه را ندارید." });

                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_SECRETARIAT });
            }

            var targetIds = (selectedMedicationRequestIds != null && selectedMedicationRequestIds.Any())
                ? selectedMedicationRequestIds
                : selectedUniqIds;

            if (targetIds == null || !targetIds.Any())
            {
                var errMsg = "لطفاً حداقل یک قلم دارو برای تحویل انتخاب نمایید.";
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = errMsg });

                TempData["ErrorMessage"] = errMsg;
                return RedirectToAction("Secretariat");
            }

            try
            {
                string receiverFullName = null;
                int? receiverPersonelCode = null;

                if (receiverPersonId.HasValue && receiverPersonId.Value > 0)
                {
                    var receiverDto = _personService.GetPersonById(receiverPersonId.Value);
                    if (receiverDto != null)
                    {
                        receiverFullName = !string.IsNullOrWhiteSpace(receiverDto.FullName)
                            ? receiverDto.FullName.Trim()
                            : $"{receiverDto.FirstName} {receiverDto.LastName}".Trim();

                        int parsedCode;
                        if (int.TryParse(Convert.ToString(receiverDto.PersonelCode), out parsedCode) && parsedCode > 0)
                        {
                            receiverPersonelCode = parsedCode;
                        }
                    }
                }

                int targetFieldId = wfFieldId ?? DEFAULT_DELIVERY_WF_FIELD_ID;
                _medicationService.DeliverMedications(targetIds, User.Identity.Name, targetFieldId, receiverPersonId, receiverFullName, receiverPersonelCode);

                var receiverMsgPart = !string.IsNullOrWhiteSpace(receiverFullName)
                    ? $" (تحویل‌گیرنده: {receiverFullName})"
                    : string.Empty;
                var okMsg = $"داروهای انتخابی با موفقیت تحویل داده شدند{receiverMsgPart} و لاگ تحویل ثبت گردید.";

                if (Request.IsAjaxRequest())
                    return Json(new { success = true, messageType = "success", message = okMsg });

                TempData["SuccessMessage"] = okMsg;
            }
            catch (Exception ex)
            {
                var errMsg = "خطا در ثبت تحویل دارو: " + ex.Message;
                if (Request.IsAjaxRequest())
                    return Json(new { success = false, messageType = "error", message = errMsg });

                TempData["ErrorMessage"] = errMsg;
            }

            return RedirectToAction("Secretariat");
        }

        /// <summary>
        /// خروجی اکسل داروهای تحویل داده شده دبیرخانه به صورت تجمیعی و انفرادی در هر فصل
        /// </summary>
        public ActionResult ExportDeliveredSeasonalToExcel(int? shYear = null, string shSeason = null)
        {
            if (!CheckUserAccess(ACCESS_SECRETARIAT))
            {
                return RedirectToAction("AccessDenied", "AccessPolicy", new { accessName = ACCESS_SECRETARIAT });
            }

            var summaryList = _medicationService.GetDeliveredSeasonalSummary(shYear, shSeason);
            var detailList = _medicationService.GetDeliveredRequestsForSeasonalExport(shYear, shSeason);

            var filterLabel = (shYear.HasValue ? $"سال {shYear.Value}" : "همه سال‌ها") +
                              (!string.IsNullOrWhiteSpace(shSeason) ? $" - فصل {shSeason}" : " - همه فصل‌ها");

            var sheets = new List<string>();

            // شیت ۱: گزارش تجمیعی فصلی با جمع میانی هر فصل
            var aggHeaders = new[] { "ردیف", "سال", "فصل", "کد رایورز", "نام دارو", "تعداد درخواست", "تعداد پرسنل", "مجموع تعداد تحویل شده" };
            var aggWidths = new[] { 45, 65, 80, 95, 220, 95, 90, 120 };
            var aggRows = new List<ExcelRowModel>();
            int idx = 1;
            var seasonGroups = summaryList
                .GroupBy(x => new { x.ShYear, x.ShSeason, x.SeasonOrder })
                .OrderByDescending(g => g.Key.ShYear)
                .ThenBy(g => g.Key.SeasonOrder)
                .ToList();

            foreach (var sg in seasonGroups)
            {
                foreach (var item in sg)
                {
                    aggRows.Add(new ExcelRowModel
                    {
                        Cells = new object[]
                        {
                            idx++,
                            item.ShYear > 0 ? item.ShYear.ToString() : "-",
                            item.ShSeason,
                            item.RayvarzId,
                            item.ProductName,
                            item.TotalRequests,
                            item.TotalPersons,
                            item.TotalQty
                        }
                    });
                }

                // ردیف جمع کل هر فصل
                aggRows.Add(new ExcelRowModel
                {
                    IsSubtotal = true,
                    Cells = new object[]
                    {
                        "",
                        sg.Key.ShYear > 0 ? sg.Key.ShYear.ToString() : "-",
                        $"جمع فصل {sg.Key.ShSeason}",
                        "",
                        "",
                        sg.Sum(x => x.TotalRequests),
                        sg.Sum(x => x.TotalPersons),
                        sg.Sum(x => x.TotalQty)
                    }
                });
            }

            var aggTotals = new object[]
            {
                "", "", "جمع کل", "", "",
                summaryList.Sum(x => x.TotalRequests),
                detailList.Select(x => x.PersonId).Distinct().Count(),
                summaryList.Sum(x => x.TotalQty)
            };
            sheets.Add(BuildExcelWorksheetAdvanced("تجمیعی فصلی", $"گزارش تجمیعی داروهای تحویل داده شده در هر فصل ({filterLabel})", aggHeaders, aggWidths, aggRows, aggTotals));

            // شیت ۲: گزارش انفرادی (جزئیات) فصلی
            var detHeaders = new[] { "ردیف", "سال", "فصل", "کد پرسنلی", "نام و نام خانوادگی پرسنل", "شخص تحویل‌گیرنده", "کد رایورز", "نام دارو", "تعداد", "محل تحویل", "شماره فرآیند", "تاریخ و ساعت تحویل", "تحویل‌دهنده", "لاگ ثبت تحویل" };
            var detWidths = new[] { 45, 60, 75, 85, 150, 155, 85, 190, 60, 120, 80, 125, 110, 260 };
            var detRows = new List<object[]>();
            idx = 1;
            foreach (var item in detailList)
            {
                var receiverDisplay = !string.IsNullOrWhiteSpace(item.ReceiverFullName)
                    ? (item.ReceiverPersonelCode.HasValue ? $"{item.ReceiverPersonelCode.Value} - {item.ReceiverFullName}" : item.ReceiverFullName)
                    : (string.IsNullOrWhiteSpace(item.FullName) ? "خود پرسنل" : item.FullName);

                var logDisplay = !string.IsNullOrWhiteSpace(item.DeliveryLog)
                    ? item.DeliveryLog
                    : $"در تاریخ {item.DeliveredDateShamsi} توسط {item.DeliveredBy} به {receiverDisplay}";

                detRows.Add(new object[]
                {
                    idx++,
                    item.ShYear.HasValue && item.ShYear.Value > 0 ? item.ShYear.Value.ToString() : "-",
                    string.IsNullOrWhiteSpace(item.ShSeason) ? "نامشخص" : item.ShSeason,
                    item.PersonelCode.HasValue ? item.PersonelCode.Value.ToString() : "-",
                    string.IsNullOrWhiteSpace(item.FullName) ? "نامشخص" : item.FullName,
                    receiverDisplay,
                    item.RayvarzId,
                    item.productName,
                    item.Qty,
                    string.IsNullOrWhiteSpace(item.DeliveryLocation) ? "دبیرخانه مرکزی" : item.DeliveryLocation,
                    item.WorkFlowHdrId,
                    item.DeliveredDateShamsi ?? "-",
                    item.DeliveredBy ?? "-",
                    logDisplay
                });
            }

            var detTotals = new object[]
            {
                "", "", "جمع کل", "", $"{detailList.Count} ردیف", "", "", "", detailList.Sum(x => x.Qty), "", "", "", "", ""
            };
            sheets.Add(BuildExcelWorksheet("انفرادی فصلی", $"گزارش انفرادی (جزئیات) داروهای تحویل داده شده در هر فصل ({filterLabel})", detHeaders, detWidths, detRows, detTotals));

            var bytes = BuildExcelWorkbookBytes(sheets);
            var suffix = (shYear.HasValue ? shYear.Value.ToString() : "AllYears") + "_" + (!string.IsNullOrWhiteSpace(shSeason) ? shSeason : "AllSeasons");
            var fileName = $"SecretariatDelivered_{suffix}_{DateTime.Now:yyyyMMdd_HHmm}.xls";
            return File(bytes, "application/vnd.ms-excel", fileName);
        }

        // =========================================================================
        // متدهای کمکی ساخت فایل اکسل چندشیته RTL استاندارد (SpreadsheetML)
        // =========================================================================
        private class ExcelRowModel
        {
            public object[] Cells { get; set; }
            public bool IsSubtotal { get; set; }
        }

        private static string XmlEscape(object value)
        {
            return SecurityElement.Escape(value == null ? string.Empty : Convert.ToString(value)) ?? string.Empty;
        }

        private static bool IsNumericValue(object value)
        {
            return value is int || value is long || value is decimal || value is double || value is float;
        }

        private static string BuildExcelWorksheet(string sheetName, string title, string[] headers, int[] widths, List<object[]> rows, object[] totalRow = null)
        {
            var wrappedRows = rows.Select(r => new ExcelRowModel { Cells = r, IsSubtotal = false }).ToList();
            return BuildExcelWorksheetAdvanced(sheetName, title, headers, widths, wrappedRows, totalRow);
        }

        private static string BuildExcelWorksheetAdvanced(string sheetName, string title, string[] headers, int[] widths, List<ExcelRowModel> rows, object[] totalRow = null)
        {
            var sb = new StringBuilder();
            var safeSheetName = XmlEscape(sheetName.Length > 31 ? sheetName.Substring(0, 31) : sheetName);

            sb.AppendFormat("<Worksheet ss:Name=\"{0}\" ss:RightToLeft=\"1\">", safeSheetName);
            sb.Append("<Table>");

            if (widths != null)
            {
                foreach (var w in widths)
                {
                    sb.AppendFormat("<Column ss:AutoFitWidth=\"0\" ss:Width=\"{0}\"/>", w);
                }
            }

            // ردیف عنوان
            sb.Append("<Row ss:Height=\"28\">");
            sb.AppendFormat("<Cell ss:MergeAcross=\"{0}\" ss:StyleID=\"TitleStyle\"><Data ss:Type=\"String\">{1}</Data></Cell>", headers.Length - 1, XmlEscape(title));
            sb.Append("</Row>");

            // ردیف سرستون‌ها
            sb.Append("<Row ss:Height=\"24\">");
            foreach (var h in headers)
            {
                sb.AppendFormat("<Cell ss:StyleID=\"HeaderStyle\"><Data ss:Type=\"String\">{0}</Data></Cell>", XmlEscape(h));
            }
            sb.Append("</Row>");

            // ردیف‌های داده
            if (rows != null && rows.Any())
            {
                int rowIndex = 0;
                foreach (var row in rows)
                {
                    var styleId = row.IsSubtotal ? "SubtotalStyle" : (rowIndex % 2 == 1 ? "AltRowStyle" : "DataStyle");
                    sb.Append("<Row ss:Height=\"20\">");
                    foreach (var cell in row.Cells)
                    {
                        var type = IsNumericValue(cell) ? "Number" : "String";
                        sb.AppendFormat("<Cell ss:StyleID=\"{0}\"><Data ss:Type=\"{1}\">{2}</Data></Cell>", styleId, type, XmlEscape(cell));
                    }
                    sb.Append("</Row>");
                    if (!row.IsSubtotal) rowIndex++;
                }
            }
            else
            {
                sb.Append("<Row ss:Height=\"22\">");
                sb.AppendFormat("<Cell ss:MergeAcross=\"{0}\" ss:StyleID=\"DataStyle\"><Data ss:Type=\"String\">داده‌ای جهت نمایش یافت نشد.</Data></Cell>", headers.Length - 1);
                sb.Append("</Row>");
            }

            // ردیف جمع کل
            if (totalRow != null)
            {
                sb.Append("<Row ss:Height=\"24\">");
                foreach (var cell in totalRow)
                {
                    var type = IsNumericValue(cell) ? "Number" : "String";
                    sb.AppendFormat("<Cell ss:StyleID=\"TotalStyle\"><Data ss:Type=\"{0}\">{1}</Data></Cell>", type, XmlEscape(cell));
                }
                sb.Append("</Row>");
            }

            sb.Append("</Table>");
            sb.Append("<WorksheetOptions xmlns=\"urn:schemas-microsoft-com:office:excel\"><DisplayRightToLeft/></WorksheetOptions>");
            sb.Append("</Worksheet>");
            return sb.ToString();
        }

        private static byte[] BuildExcelWorkbookBytes(List<string> worksheets)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.Append("<?mso-application progid=\"Excel.Sheet\"?>");
            sb.Append("<Workbook xmlns=\"urn:schemas-microsoft-com:office:spreadsheet\" ");
            sb.Append("xmlns:o=\"urn:schemas-microsoft-com:office:office\" ");
            sb.Append("xmlns:x=\"urn:schemas-microsoft-com:office:excel\" ");
            sb.Append("xmlns:ss=\"urn:schemas-microsoft-com:office:spreadsheet\">");

            sb.Append("<Styles>");
            sb.Append("<Style ss:ID=\"Default\" ss:Name=\"Normal\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\" ss:WrapText=\"1\"/><Font ss:FontName=\"Tahoma\" ss:Size=\"10\"/></Style>");
            sb.Append("<Style ss:ID=\"TitleStyle\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/><Font ss:FontName=\"Tahoma\" ss:Size=\"12\" ss:Bold=\"1\" ss:Color=\"#0F172A\"/><Interior ss:Color=\"#E0F2FE\" ss:Pattern=\"Solid\"/><Borders><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#0284C7\"/></Borders></Style>");
            sb.Append("<Style ss:ID=\"HeaderStyle\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\" ss:WrapText=\"1\"/><Font ss:FontName=\"Tahoma\" ss:Size=\"10\" ss:Bold=\"1\" ss:Color=\"#FFFFFF\"/><Interior ss:Color=\"#1E40AF\" ss:Pattern=\"Solid\"/><Borders><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/></Borders></Style>");
            sb.Append("<Style ss:ID=\"DataStyle\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\" ss:WrapText=\"1\"/><Font ss:FontName=\"Tahoma\" ss:Size=\"10\"/><Borders><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/></Borders></Style>");
            sb.Append("<Style ss:ID=\"AltRowStyle\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\" ss:WrapText=\"1\"/><Font ss:FontName=\"Tahoma\" ss:Size=\"10\"/><Interior ss:Color=\"#F8FAFC\" ss:Pattern=\"Solid\"/><Borders><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#CBD5E1\"/></Borders></Style>");
            sb.Append("<Style ss:ID=\"SubtotalStyle\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/><Font ss:FontName=\"Tahoma\" ss:Size=\"10\" ss:Bold=\"1\" ss:Color=\"#0369A1\"/><Interior ss:Color=\"#F0F9FF\" ss:Pattern=\"Solid\"/><Borders><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#7DD3FC\"/><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#7DD3FC\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#7DD3FC\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#7DD3FC\"/></Borders></Style>");
            sb.Append("<Style ss:ID=\"TotalStyle\"><Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/><Font ss:FontName=\"Tahoma\" ss:Size=\"10\" ss:Bold=\"1\" ss:Color=\"#065F46\"/><Interior ss:Color=\"#D1FAE5\" ss:Pattern=\"Solid\"/><Borders><Border ss:Position=\"Bottom\" ss:LineStyle=\"Continuous\" ss:Weight=\"2\" ss:Color=\"#10B981\"/><Border ss:Position=\"Left\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#10B981\"/><Border ss:Position=\"Right\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#10B981\"/><Border ss:Position=\"Top\" ss:LineStyle=\"Continuous\" ss:Weight=\"1\" ss:Color=\"#10B981\"/></Borders></Style>");
            sb.Append("</Styles>");

            foreach (var sheet in worksheets)
            {
                sb.Append(sheet);
            }

            sb.Append("</Workbook>");

            var preamble = Encoding.UTF8.GetPreamble();
            var bodyBytes = Encoding.UTF8.GetBytes(sb.ToString());
            var result = new byte[preamble.Length + bodyBytes.Length];
            Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
            Buffer.BlockCopy(bodyBytes, 0, result, preamble.Length, bodyBytes.Length);
            return result;
        }
    }
}