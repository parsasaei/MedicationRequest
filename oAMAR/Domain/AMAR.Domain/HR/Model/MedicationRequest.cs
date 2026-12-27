using System;
using AMAR.Domain.General.Model;
using AMAR.Domain.ProductDevelopment.Model;

namespace AMAR.Domain.HR.Model
{
    /// <summary>
    /// مدل موجودیت جدول gen.MedicationRequest
    /// </summary>
    public class MedicationRequest
    {
        public int MedicationRequestId { get; set; }
        public int UniqId { get => MedicationRequestId; set => MedicationRequestId = value; }
        public int WorkFlowHdrId { get; set; }
        public int PersonId { get; set; }
        public int ProductId { get; set; }
        public string productName { get; set; }
        public int Qty { get; set; }
        public string DeliveryLocation { get; set; }
        public int? ShYear { get; set; }
        public string ShSeason { get; set; }
        public int Status { get; set; }

        // فیلدهای تکمیلی جهت اسنپ‌شات، صدور حواله انبار و تحویل دبیرخانه
        public Guid? SnapshotId { get; set; }
        public DateTime? SnapshotDate { get; set; }
        public DateTime? IssuedDate { get; set; }
        public string IssuedBy { get; set; }
        public DateTime? DeliveredDate { get; set; }
        public string DeliveredBy { get; set; }
        public int? ReceiverPersonId { get; set; }
        public string ReceiverFullName { get; set; }
        public int? ReceiverPersonelCode { get; set; }
        public string DeliveryLog { get; set; }
        public DateTime CreatedDate { get; set; }

        // ارتباط ناوبری با جدول شخص جهت Include شدن مستقیم
        public virtual Person Person { get; set; }
        public virtual Person ReceiverPerson { get; set; }
        public virtual Product Product { get; set; }
    }
}