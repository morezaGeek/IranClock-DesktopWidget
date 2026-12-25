using System;
using System.Globalization;

namespace TehranWidget.Services
{
    public sealed class TehranClockService
    {
        private readonly TimeZoneInfo _tehranTimeZone;
        private readonly PersianCalendar _persianCalendar = new PersianCalendar();

        private static readonly string[] ShamsiMonths =
        {
            "Farvardin", "Ordibehesht", "Khordad", "Tir", "Mordad", "Shahrivar",
            "Mehr", "Aban", "Azar", "Dey", "Bahman", "Esfand"
        };

        private static readonly string[] ShamsiMonthsShort =
        {
            "Far", "Ord", "Kho", "Tir", "Mor", "Sha",
            "Meh", "Aba", "Aza", "Dey", "Bah", "Esf"
        };

        public TehranClockService()
        {
            try
            {
                _tehranTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
            }
            catch
            {
                _tehranTimeZone = TimeZoneInfo.CreateCustomTimeZone(
                    "IRST",
                    TimeSpan.FromMinutes(210),
                    "Tehran (IRST)",
                    "Iran Standard Time");
            }
        }

        public DateTime GetTehranNow()
        {
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _tehranTimeZone);
        }

        public string FormatFullJalali(DateTime tehranDateTime)
        {
            int year = _persianCalendar.GetYear(tehranDateTime);
            int month = _persianCalendar.GetMonth(tehranDateTime);
            int day = _persianCalendar.GetDayOfMonth(tehranDateTime);
            string weekday = tehranDateTime.ToString("dddd", CultureInfo.InvariantCulture);
            string monthName = ShamsiMonths[month - 1];
            return string.Format(CultureInfo.InvariantCulture, "{0}, {1} {2} {3}", weekday, day, monthName, year);
        }

        public string FormatNumericJalali(DateTime tehranDateTime)
        {
            int year = _persianCalendar.GetYear(tehranDateTime);
            int month = _persianCalendar.GetMonth(tehranDateTime);
            int day = _persianCalendar.GetDayOfMonth(tehranDateTime);
            return string.Format(CultureInfo.InvariantCulture, "{0:0000} / {1:00} / {2:00}", year, month, day);
        }

        public string FormatCompactNumericJalali(DateTime tehranDateTime)
        {
            int year = _persianCalendar.GetYear(tehranDateTime);
            int month = _persianCalendar.GetMonth(tehranDateTime);
            int day = _persianCalendar.GetDayOfMonth(tehranDateTime);
            return string.Format(CultureInfo.InvariantCulture, "{0:0000}/{1:00}/{2:00}", year, month, day);
        }

        public string FormatShortNameJalali(DateTime tehranDateTime)
        {
            int year = _persianCalendar.GetYear(tehranDateTime);
            int month = _persianCalendar.GetMonth(tehranDateTime);
            int day = _persianCalendar.GetDayOfMonth(tehranDateTime);
            return string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}", day, ShamsiMonths[month - 1], year);
        }

        public string FormatShortJalali(DateOnly date)
        {
            DateTime dt = date.ToDateTime(TimeOnly.MinValue);
            int month = _persianCalendar.GetMonth(dt);
            int day = _persianCalendar.GetDayOfMonth(dt);
            return string.Format(CultureInfo.InvariantCulture, "{0} {1}", day, ShamsiMonths[month - 1]);
        }

        public string FormatFullJalali(DateOnly date)
        {
            return FormatFullJalali(date.ToDateTime(TimeOnly.MinValue));
        }

        public string FormatGregorian(DateTime tehranDateTime)
        {
            return tehranDateTime.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        }

        public string FormatCompactNumericGregorian(DateTime tehranDateTime)
        {
            return tehranDateTime.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
        }

        public string FormatTwoLineBothDates(DateTime tehranDateTime)
        {
            int month = _persianCalendar.GetMonth(tehranDateTime);
            int day = _persianCalendar.GetDayOfMonth(tehranDateTime);
            string gregShort = tehranDateTime.ToString("MMM d", CultureInfo.InvariantCulture);
            return string.Format(CultureInfo.InvariantCulture, "{0} {1} · {2}", day, ShamsiMonthsShort[month - 1], gregShort);
        }
    }
}
