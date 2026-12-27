using AMAR.Application.Contract.HR.DTO;
using AMAR.Common;
using AMAR.Domain.HR.Model;
using System;
using System.Globalization;

namespace AMAR.Application.HR.Mapper
{
    public static class MedicationRequestMapper
    {
        private static readonly PersianCalendar pc = new PersianCalendar();

        public static string ToShamsi(this DateTime? dt)
        {
            if (!dt.HasValue) return string.Empty;
            var d = dt.Value;
            return $"{pc.GetYear(d):0000}/{pc.GetMonth(d):00}/{pc.GetDayOfMonth(d):00} {d:HH:mm}";
        }

        public static int GetShamsiYear(DateTime? dt)
        {
            if (!dt.HasValue) return 0;
            return pc.GetYear(dt.Value);
        }

        public static string GetShamsiSeason(DateTime? dt)
        {
            if (!dt.HasValue) return "نامشخص";
            int month = pc.GetMonth(dt.Value);
            if (month >= 1 && month <= 3) return "بهار";
            if (month >= 4 && month <= 6) return "تابستان";
            if (month >= 7 && month <= 9) return "پاییز";
            return "زمستان";
        }

        public static int GetSeasonOrder(string season)
        {
            if (string.IsNullOrWhiteSpace(season)) return 99;
            var s = season.Trim();
            if (s.Contains("بهار")) return 1;
            if (s.Contains("تابستان")) return 2;
            if (s.Contains("پاییز") || s.Contains("پائیز")) return 3;
            if (s.Contains("زمستان")) return 4;
            return 99;
        }

        public static string GetStatusTitle(int status)
        {
            switch ((MedicationStatus)status)
            {
                case MedicationStatus.Pending:
                    return "در انتظار بررسی انبار";
                case MedicationStatus.Snapshotted:
                    return "در اسنپ‌شات (در حال صدور حواله)";
                case MedicationStatus.Issued:
                    return "حواله صادر شده (آماده تحویل دبیرخانه)";
                case MedicationStatus.Delivered:
                    return "تحویل شده به پرسنل";
                default:
                    return "نامشخص";
            }
        }

        public static MedicationRequestDTO ToDTO(MedicationRequest entity)
        {
            if (entity == null) return null;

            return new MedicationRequestDTO
            {
                MedicationRequestId = entity.MedicationRequestId,
                WorkFlowHdrId = entity.WorkFlowHdrId,
                PersonId = entity.PersonId,
                ProductId = entity.ProductId,
                productName = entity.productName,
                Qty = entity.Qty,
                DeliveryLocation = entity.DeliveryLocation,
                ShYear = entity.ShYear,
                ShSeason = entity.ShSeason,
                Status = entity.Status,
                StatusTitle = GetStatusTitle(entity.Status),

                SnapshotId = entity.SnapshotId,
                SnapshotDate = entity.SnapshotDate,
                SnapshotDateShamsi = entity.SnapshotDate.ToShamsi(),

                IssuedDate = entity.IssuedDate,
                IssuedDateShamsi = entity.IssuedDate.ToShamsi(),
                IssuedBy = entity.IssuedBy,

                DeliveredDate = entity.DeliveredDate,
                DeliveredDateShamsi = entity.DeliveredDate.ToShamsi(),
                DeliveredBy = entity.DeliveredBy,
                ReceiverPersonId = entity.ReceiverPersonId,
                ReceiverFullName = !string.IsNullOrWhiteSpace(entity.ReceiverFullName)
                    ? entity.ReceiverFullName
                    : (entity.ReceiverPerson != null
                        ? (!string.IsNullOrWhiteSpace(entity.ReceiverPerson.FullName)
                            ? entity.ReceiverPerson.FullName.Trim()
                            : $"{entity.ReceiverPerson.FirstName} {entity.ReceiverPerson.LastName}".Trim())
                        : null),
                ReceiverPersonelCode = entity.ReceiverPersonelCode ?? entity.ReceiverPerson?.PersonelCode,
                DeliveryLog = entity.DeliveryLog,

                // از فیلد PersonelCode با تایپ int خوانده می‌شود
                PersonelCode = entity.Person?.PersonelCode,
                FullName = entity.Person != null
                    ? (!string.IsNullOrWhiteSpace(entity.Person.FullName)
                        ? entity.Person.FullName.Trim()
                        : $"{entity.Person.FirstName} {entity.Person.LastName}".Trim())
                    : null,
                NationalCode = entity.Person?.NationalCode,
                Mobile = entity.Person?.moblie,
                RayvarzId = entity.Product != null ? entity.Product.RayvarzId : 0
            };
        }
    }
}
