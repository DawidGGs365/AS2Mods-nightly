using System;
using UnofficialUpdate.TabletExt;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UnofficialUpdate.RealisticBank
{
    /// <summary>
    /// The Bank tablet app, hosted by TabletExt (button, window, scrollable app bar, title, background).
    /// The window is rebuilt by the game on every open, so <see cref="Build"/> runs each time; values refresh
    /// on show and twice a second while open (live balance).
    /// </summary>
    internal static class BankApp
    {
        private static readonly Color Red = TabletUi.Hex(0xBC1513), Green = TabletUi.Hex(0x2E7D32);

        private static TabletApp _app = null!;
        private static float _nextRefresh;

        private static TMP_Text? _balance, _rating, _status, _preview, _loanInfo;
        private static GameObject? _newLoan, _activeLoan;
        private static Slider? _amount, _days;
        private static Button? _take, _repay;
        private static TMP_Text? _wRent, _wWages, _wLoanPaid, _wLoanIn, _wIn, _wOut, _wNet;
        private static float _shownMax = -1;

        public static void Register()
        {
            _app = TabletApps.Register(Module.Id, "Bank")
                .SetTitle(() => Loc.T("Bank"))
                .Tooltip(() => Loc.T("Loans, rent and your weekly cash flow."))
                .IconFromGame("UI_Cash_1", "UI_Cash_2", "UI_Coin", "Summary_Money_Sticker");
            _app.Visible(Module.Enabled.Value);
            Module.Enabled.SettingChanged += (_, _) => _app.Visible(Module.Enabled.Value);
            _app.OnBuild(Build);
            _app.OnShow(Refresh);
            _app.OnUpdate(() =>
            {
                if (Time.unscaledTime < _nextRefresh) return;
                _nextRefresh = Time.unscaledTime + 0.5f;
                Refresh();
            });
        }

        // ------------------------------------------------------------------ build

        private static void Build(RectTransform content)
        {
            _shownMax = -1;
            var col = TabletUi.Column(content);

            TabletUi.Header(col, Loc.T("Account"));
            _balance = TabletUi.Text(col, "", 1.15f, bold: true);
            _rating = TabletUi.Text(col, "");

            TabletUi.Header(col, Loc.T("Loan"));
            _newLoan = TabletUi.Column(col).gameObject;
            _amount = TabletUi.Slider(_newLoan.transform, Loc.T("Amount"), 100, 1000, 1000, 100, _ => UpdatePreview());
            _days = TabletUi.Slider(_newLoan.transform, Loc.T("Days to repay"), 1, Bank.MaxLoanDays, 7, 1, _ => UpdatePreview());
            _preview = TabletUi.Text(_newLoan.transform, "");
            _take = TabletUi.Button(_newLoan.transform, Loc.T("Take loan"), OnTake);

            _activeLoan = TabletUi.Column(col).gameObject;
            _loanInfo = TabletUi.Text(_activeLoan.transform, "", lines: 3);
            _repay = TabletUi.Button(_activeLoan.transform, Loc.T("Repay early"), OnRepay);

            _status = TabletUi.Text(col, "");

            TabletUi.Header(col, Loc.T("Last 7 days"));
            _wRent = TabletUi.Text(col, "");
            _wWages = TabletUi.Text(col, "");
            _wLoanPaid = TabletUi.Text(col, "");
            _wLoanIn = TabletUi.Text(col, "");
            _wIn = TabletUi.Text(col, "");
            _wOut = TabletUi.Text(col, "");
            _wNet = TabletUi.Text(col, "", 1.1f, bold: true);
        }

        // ------------------------------------------------------------------ actions

        private static void OnTake()
        {
            if (_amount == null || _days == null) return;
            var why = Bank.TakeLoan(_amount.value, (int)_days.value);
            ShowStatus(why ?? Loc.T("Loan of {0} received.", Bank.Usd(_amount.value)), why != null);
            Refresh();
        }

        private static void OnRepay()
        {
            var why = Bank.RepayEarly();
            ShowStatus(why ?? Loc.T("Loan repaid. You're debt free!"), why != null);
            Refresh();
        }

        private static void ShowStatus(string text, bool error)
        {
            if (_status == null) return;
            _status.text = text;
            _status.color = error ? Red : Green;
        }

        // ------------------------------------------------------------------ refresh

        private static void UpdatePreview()
        {
            if (_preview == null || _amount == null || _days == null) return;
            float amount = _amount.value;
            int days = (int)_days.value;
            float total = Bank.TotalFor(amount);
            _preview.text = Loc.T("You get <b>{0}</b>, repay <b>{1}</b> - {2} a day.", Bank.Usd(amount), Bank.Usd(total), Bank.Usd(Mathf.Ceil(total / days)));
            if (_take != null) _take.interactable = Bank.CannotBorrowReason(amount, days) == null;
        }

        private static void Refresh()
        {
            if (!_app.IsOpen || _balance == null) return;
            var s = Bank.State;
            float bal = Bank.Balance;
            _balance.text = Loc.T("Balance: {0}", $"<color=#{(bal < 0 ? "BC1513" : "1D1E24")}>{Bank.Usd(bal)}</color>");
            string rent = Module.RentEnabled.Value ? Loc.T("Rent: {0} a day", Bank.Usd(Bank.DailyRent)) : Loc.T("Rent: off");
            _rating!.text = Loc.T("Stars: {0}  -  loan limit {1}, interest {2}%  -  {3}", Bank.Stars, Bank.Usd(Bank.MaxLoan), Bank.InterestPct.ToString("0.#"), rent);

            bool hasLoan = s.HasLoan;
            _newLoan!.SetActive(!hasLoan);
            _activeLoan!.SetActive(hasLoan);
            if (!hasLoan && _amount != null)
            {
                float max = Mathf.Max(100f, Mathf.Floor(Bank.MaxLoan / 100f) * 100f);
                if (Math.Abs(max - _shownMax) > 0.5f)
                {
                    _shownMax = max;
                    _amount.maxValue = max;
                    if (_amount.value > max || _amount.value < 100) _amount.value = Mathf.Min(max, 1000);
                }
                UpdatePreview();
            }
            if (hasLoan)
            {
                _loanInfo!.text = Loc.T("Borrowed {0} at {1}%  -  owed <b>{2}</b> of {3}", Bank.Usd(s.Principal), s.InterestPct.ToString("0.#"), Bank.Usd(s.Remaining), Bank.Usd(s.TotalOwed)) + "\n" +
                                  Loc.T("Installment: {0} a day  -  days paid: {1}/{2}", Bank.Usd(s.DailyInstallment), s.DaysPaid, s.DaysTotal);
                _repay!.interactable = Bank.CanRepayEarly;
            }

            var w = s.Week(Bank.Today);
            float net = w.LoanIn + w.OtherIn - w.Rent - w.Wages - w.LoanPaid - w.OtherOut;
            _wRent!.text = Loc.T("Rent paid:  {0}", "-" + Bank.Usd(w.Rent));
            _wWages!.text = Loc.T("Worker wages:  {0}", "-" + Bank.Usd(w.Wages));
            _wLoanPaid!.text = Loc.T("Loan payments:  {0}", "-" + Bank.Usd(w.LoanPaid));
            _wLoanIn!.text = Loc.T("Loans received:  {0}", "+" + Bank.Usd(w.LoanIn));
            _wIn!.text = Loc.T("Other income:  {0}", "+" + Bank.Usd(w.OtherIn));
            _wOut!.text = Loc.T("Other expenses:  {0}", "-" + Bank.Usd(w.OtherOut));
            _wNet!.text = Loc.T("Net:  {0}", $"<color=#{(net < 0 ? "BC1513" : "2E7D32")}>{(net < 0 ? "-" : "+")}{Bank.Usd(Mathf.Abs(net))}</color>");
        }
    }
}
