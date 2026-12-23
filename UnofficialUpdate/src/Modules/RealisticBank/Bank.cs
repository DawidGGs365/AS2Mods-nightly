using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.RealisticBank
{
    public enum MoneyCategory { Other, Rent, LoanPaid, LoanIn, Wages }

    /// <summary>Bank rules. All money moves go through <see cref="Money"/> so the weekly ledger can label them.</summary>
    public static class Bank
    {
        public const float MinInterestPct = 5f;
        public const int MaxLoanDays = 30;
        public const float BaseRent = 100f;               // a day, times the difficulty's price multiplier
        public const float LoanAtZeroStars = 2000f, LoanAtMaxStars = 100000f, MaxStars = 10f;
        public const float InterestAtZeroStars = 20f, InterestDiscountPerStar = 1.5f;
        public const int MissedPaymentPenalty = 250;      // reputation

        /// <summary>Category of the bank operation currently changing money (read by the currency patch).</summary>
        internal static MoneyCategory? CurrentCategory;

        private static CurrencyManager? _currency;
        private static ReputationManager? _reputation;
        private static WorldTimeManager? _time;
        private static NotificationsSystem? _notifications;
        private static DifficultyLevelManager? _difficulty;

        public static BankState State => BankState.Current;

        public static CurrencyManager? Currency => _currency != null ? _currency : (_currency = Object.FindObjectOfType<CurrencyManager>());
        public static ReputationManager? Reputation => _reputation != null ? _reputation : (_reputation = Object.FindObjectOfType<ReputationManager>());
        public static WorldTimeManager? Time => _time != null ? _time : (_time = Object.FindObjectOfType<WorldTimeManager>());
        private static NotificationsSystem? Notifications => _notifications != null ? _notifications : (_notifications = Object.FindObjectOfType<NotificationsSystem>());

        public static bool InGame => Currency != null && Time != null;
        public static float Balance => Currency?.Currency ?? 0f;
        public static int Today => Time?.Days ?? 0;
        public static int Stars => Reputation?.GetStar() ?? 0;

        private static DifficultyLevelManager? Difficulty => _difficulty != null ? _difficulty : (_difficulty = Object.FindObjectOfType<DifficultyLevelManager>());

        /// <summary>Game difficulty multiplier (PriceMultiplier), 1 if unavailable.</summary>
        private static float DifficultyMul(SettingName setting)
        {
            if (Difficulty == null) return 1f;
            try
            {
                float v = Difficulty.GetDifficultySettingFloat(setting);
                return v > 0.01f ? v : 1f;
            }
            catch { return 1f; }
        }

        public static float PriceMul => DifficultyMul(SettingName.PriceMultiplier);

        /// <summary>Rent actually charged: $100 x the difficulty's price multiplier, like the game's own prices.</summary>
        public static float DailyRent => Mathf.Round(BaseRent * PriceMul);

        /// <summary>Loan limit: $2,000 at 0 reputation stars, rising evenly to $100,000 at 10 stars.</summary>
        public static float MaxLoan => Mathf.Round((LoanAtZeroStars + (LoanAtMaxStars - LoanAtZeroStars) * Mathf.Clamp(Stars, 0, MaxStars) / MaxStars) / 100f) * 100f;

        public static float InterestPct => Mathf.Max(MinInterestPct, InterestAtZeroStars - InterestDiscountPerStar * Stars);

        public static float TotalFor(float amount) => Mathf.Round(amount * (1f + InterestPct / 100f));

        /// <summary>Null if a loan can be taken now, otherwise the reason.</summary>
        public static string? CannotBorrowReason(float amount, int days)
        {
            if (!InGame || !Module.Enabled.Value) return Loc.T("No game loaded.");
            if (State.HasLoan) return Loc.T("Pay off your current loan first.");
            if (Balance < 0f) return Loc.T("The bank doesn't lend to accounts in debt.");
            if (amount <= 0f || amount > MaxLoan + 0.5f) return Loc.T("Your limit is {0}.", Usd(MaxLoan));
            if (days < 1 || days > MaxLoanDays) return Loc.T("Term must be 1-{0} days.", MaxLoanDays);
            return null;
        }

        public static string? TakeLoan(float amount, int days)
        {
            var why = CannotBorrowReason(amount, days);
            if (why != null) return why;

            float total = TotalFor(amount);
            var s = State;
            s.Principal = amount;
            s.InterestPct = InterestPct;
            s.TotalOwed = total;
            s.Remaining = total;
            s.DaysTotal = days;
            s.DaysPaid = 0;
            s.DailyInstallment = Mathf.Ceil(total / days);
            Money(amount, MoneyCategory.LoanIn);
            Module.Log.LogInfo($"Loan taken: {amount} for {days} days at {s.InterestPct:0.#}% -> owes {total}.");
            return null;
        }

        public static bool CanRepayEarly => State.HasLoan && Balance >= State.Remaining;

        public static string? RepayEarly()
        {
            if (!State.HasLoan) return Loc.T("No active loan.");
            if (Balance < State.Remaining) return Loc.T("Not enough money.");
            float amount = State.Remaining;
            Money(-amount, MoneyCategory.LoanPaid);
            State.ClearLoan();
            Notify(Loc.T("Loan repaid early: {0}", Usd(amount)), NotificationType.Success);
            Module.Log.LogInfo($"Loan repaid early ({amount}).");
            return null;
        }

        /// <summary>Called once per real day change (see Patches.SyncDay).</summary>
        public static void OnNewDay(int day)
        {
            var s = State;
            s.LastProcessedDay = day;
            // Bank off: nothing is charged and a running loan is paused (its state stays in the save).
            if (!Module.Enabled.Value || Currency == null) return;

            if (Module.RentEnabled.Value)
            {
                float rent = DailyRent;
                Money(-rent, MoneyCategory.Rent);
                if (Balance < 0f) Missed(Loc.T("Rent of {0} left you in debt", Usd(rent)));
                else Notify(Loc.T("Rent paid: {0}", Usd(rent)), NotificationType.Information);
            }

            if (s.HasLoan)
            {
                float pay = Mathf.Min(s.DailyInstallment, s.Remaining);
                Money(-pay, MoneyCategory.LoanPaid);
                s.Remaining -= pay;
                s.DaysPaid++;
                bool done = s.Remaining <= 0.005f;
                if (done) s.ClearLoan();

                if (Balance < 0f) Missed(Loc.T("Loan installment of {0} left you in debt", Usd(pay)));
                else if (done) Notify(Loc.T("Final loan installment paid: {0}. Loan closed!", Usd(pay)), NotificationType.Success);
                else Notify(Loc.T("Loan installment paid: {0} ({1}/{2})", Usd(pay), s.DaysPaid, s.DaysTotal), NotificationType.Information);
            }

            Module.Log.LogDebug($"Day {day} processed. Balance {Balance:0.##}. {s}");
        }

        /// <summary>"$1,250": the game's dollar format.</summary>
        internal static string Usd(float amount) => "$" + amount.ToString("N0");

        private static void Missed(string what)
        {
            int penalty = MissedPaymentPenalty;
            if (Reputation != null)
            {
                Reputation.ChangeReputation(-penalty, true);
                Notify(Loc.T("{0}! Reputation -{1}", what, penalty), NotificationType.Warning);
            }
            else Notify(Loc.T("{0}!", what), NotificationType.Warning);
        }

        internal static void Money(float amount, MoneyCategory category)
        {
            if (Currency == null) return;
            CurrentCategory = category;
            try { Currency.ChangeCurrencyByAmount(amount, true); }   // true = no difficulty multiplier, exact amounts
            finally { CurrentCategory = null; }
        }

        /// <summary>Records a real currency change in today's ledger (called from the currency patch).</summary>
        internal static void Record(float amount)
        {
            if (!Module.Enabled.Value || Time == null || Mathf.Abs(amount) < 0.0001f) return;
            // While a save loads, the day counter still holds the pre-load value (e.g. 1 instead of 6).
            if (State.LastProcessedDay >= 0 && Today < State.LastProcessedDay) return;
            var l = State.Ledger(Today);
            switch (CurrentCategory ?? MoneyCategory.Other)
            {
                case MoneyCategory.Rent: l.Rent -= amount; break;
                case MoneyCategory.LoanPaid: l.LoanPaid -= amount; break;
                case MoneyCategory.LoanIn: l.LoanIn += amount; break;
                case MoneyCategory.Wages: l.Wages -= amount; break;
                default:
                    if (amount > 0) l.OtherIn += amount; else l.OtherOut -= amount;
                    break;
            }
        }

        // ---- notifications: the game's own popups; text goes in as rotating I2 terms "RealisticBank/n0..63" ----

        private static int _termId;

        internal static void Notify(string text, NotificationType type)
        {
            if (Notifications == null) return;
            try
            {
                string term = "RealisticBank/n" + (++_termId % 64);
                if (!I2Terms.Set(term, text)) return;
                Notifications.SendNotificationLocal(term, type, HandlerType.Side, null, NotificationIndicator.None);
            }
            catch (Exception ex) { Module.Log.LogWarning($"Popup failed ({text}): {ex.Message}"); }
        }
    }
}
