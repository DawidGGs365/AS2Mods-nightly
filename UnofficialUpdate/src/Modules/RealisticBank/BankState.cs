using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace UnofficialUpdate.RealisticBank
{
    /// <summary>Money movements of one in-game day.</summary>
    public sealed class DayLedger
    {
        public int Day { get; set; }
        public float Rent { get; set; }          // paid (positive number)
        public float LoanPaid { get; set; }      // installments + early repayment (positive number)
        public float LoanIn { get; set; }        // loans received
        public float OtherIn { get; set; }
        public float OtherOut { get; set; }      // positive number
        public float Wages { get; set; }         // worker wages (positive number)
    }

    /// <summary>
    /// Everything the bank remembers. Stored inside the save file as one extra string in
    /// SaveData.UnlockedPadlocks ("RealisticBank|1|&lt;base64 json&gt;"); the game only ever calls
    /// Contains(padlockGuid) on that list, so the entry is inert even without the mod.
    /// </summary>
    public sealed class BankState
    {
        public const string Prefix = "RealisticBank|1|";
        private const int KeepDays = 8;

        public static BankState Current { get; set; } = new();

        /// <summary>Last day whose rent/installment was processed. -1 = not known yet (fresh state).</summary>
        public int LastProcessedDay { get; set; } = -1;

        // ---- active loan (Remaining <= 0 = no loan) ----
        public float Principal { get; set; }
        public float TotalOwed { get; set; }
        public float Remaining { get; set; }
        public float DailyInstallment { get; set; }
        public int DaysTotal { get; set; }
        public int DaysPaid { get; set; }
        public float InterestPct { get; set; }

        public List<DayLedger> Days { get; set; } = new();

        /// <summary>2 = ledger recorded from real balance changes (1.0.1+). Older ledgers were inflated on every load.</summary>
        public int LedgerVersion { get; set; }
        public const int CurrentLedgerVersion = 2;

        public bool HasLoan => Remaining > 0.005f;

        public void ClearLoan()
        {
            Principal = TotalOwed = Remaining = DailyInstallment = InterestPct = 0f;
            DaysTotal = DaysPaid = 0;
        }

        public DayLedger Ledger(int day)
        {
            var l = Days.FirstOrDefault(d => d.Day == day);
            if (l == null)
            {
                l = new DayLedger { Day = day };
                Days.Add(l);
                Days.RemoveAll(d => d.Day <= day - KeepDays || d.Day > day);   // also drops days "from the future" (older save loaded)
                Days.Sort((a, b) => a.Day.CompareTo(b.Day));
            }
            return l;
        }

        /// <summary>Sum of the last 7 days including today.</summary>
        public DayLedger Week(int today)
        {
            var w = new DayLedger { Day = today };
            foreach (var d in Days.Where(d => d.Day > today - 7 && d.Day <= today))
            {
                w.Rent += d.Rent; w.LoanPaid += d.LoanPaid; w.LoanIn += d.LoanIn;
                w.OtherIn += d.OtherIn; w.OtherOut += d.OtherOut; w.Wages += d.Wages;
            }
            return w;
        }

        public string Encode()
        {
            LedgerVersion = CurrentLedgerVersion;
            return Prefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this)));
        }

        public static bool TryDecode(string entry, out BankState state)
        {
            state = null!;
            if (entry == null || !entry.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            try
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(entry.Substring(Prefix.Length)));
                state = JsonSerializer.Deserialize<BankState>(json) ?? new BankState();
                state.Days ??= new List<DayLedger>();
                if (state.LedgerVersion < CurrentLedgerVersion && state.Days.Count > 0)
                {
                    Module.Log.LogInfo("Old 7-day history from Realistic Bank 1.0.0 was inflated by save loads - cleared once.");
                    state.Days.Clear();
                }
                return true;
            }
            catch (Exception ex)
            {
                Module.Log.LogError($"Bank entry in save is corrupt, starting fresh: {ex.Message}");
                state = new BankState();
                return true;
            }
        }

        public override string ToString()
            => HasLoan
                ? $"loan {Remaining:0.##}/{TotalOwed:0.##} ({DaysPaid}/{DaysTotal} days, {DailyInstallment:0.##}/day), lastDay={LastProcessedDay}"
                : $"no loan, lastDay={LastProcessedDay}";
    }
}
