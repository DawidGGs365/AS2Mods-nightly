using System.Collections.Generic;

namespace UnofficialUpdate.RealisticBank
{
    /// <summary>
    /// Translations for the shared <see cref="UnofficialUpdate.Loc"/>. Column order: pl, de, fr, it, es, pt-BR, ru, tr, ja, ko, zh-CN, zh-TW.
    /// {0}, {1}... are already formatted values ("$1,250", day counts). Texts avoid number agreement ("1 day" / "5 days")
    /// so one form works for every amount in every language.
    /// </summary>
    internal static class Strings
    {
        internal static Dictionary<string, string[]> Build() => new Dictionary<string, string[]>
        {
            // ---- tablet app
            ["Bank"] = new[] { "Bank", "Bank", "Banque", "Banca", "Banco", "Banco", "Банк", "Banka", "銀行", "은행", "银行", "銀行" },
            ["Loans, rent and your weekly cash flow."] = new[]
            {
                "Pożyczki, czynsz i tygodniowy przepływ gotówki.", "Kredite, Miete und dein wöchentlicher Geldfluss.",
                "Prêts, loyer et votre trésorerie de la semaine.", "Prestiti, affitto e il tuo flusso di cassa settimanale.",
                "Préstamos, alquiler y tu flujo de caja semanal.", "Empréstimos, aluguel e seu fluxo de caixa semanal.",
                "Кредиты, аренда и ваш денежный поток за неделю.", "Krediler, kira ve haftalık nakit akışın.",
                "ローン、家賃、1週間の収支。", "대출, 임대료, 주간 현금 흐름.", "贷款、租金和每周现金流。", "貸款、租金和每週現金流。",
            },
            ["Account"] = new[] { "Konto", "Konto", "Compte", "Conto", "Cuenta", "Conta", "Счёт", "Hesap", "口座", "계좌", "账户", "帳戶" },
            ["Loan"] = new[] { "Pożyczka", "Kredit", "Prêt", "Prestito", "Préstamo", "Empréstimo", "Кредит", "Kredi", "ローン", "대출", "贷款", "貸款" },
            ["Last 7 days"] = new[] { "Ostatnie 7 dni", "Letzte 7 Tage", "7 derniers jours", "Ultimi 7 giorni", "Últimos 7 días", "Últimos 7 dias", "Последние 7 дней", "Son 7 gün", "過去7日間", "최근 7일", "最近7天", "最近7天" },
            ["Amount"] = new[] { "Kwota", "Betrag", "Montant", "Importo", "Cantidad", "Valor", "Сумма", "Tutar", "金額", "금액", "金额", "金額" },
            ["Days to repay"] = new[] { "Dni na spłatę", "Tage bis zur Rückzahlung", "Jours pour rembourser", "Giorni per rimborsare", "Días para devolver", "Dias para pagar", "Дней на погашение", "Geri ödeme süresi (gün)", "返済日数", "상환 기간(일)", "还款天数", "還款天數" },
            ["Take loan"] = new[] { "Weź pożyczkę", "Kredit aufnehmen", "Emprunter", "Prendi il prestito", "Pedir préstamo", "Pegar empréstimo", "Взять кредит", "Kredi al", "借りる", "대출받기", "申请贷款", "申請貸款" },
            ["Repay early"] = new[] { "Spłać wcześniej", "Vorzeitig zurückzahlen", "Rembourser en avance", "Rimborsa in anticipo", "Devolver antes", "Quitar antecipado", "Погасить досрочно", "Erken öde", "繰り上げ返済", "조기 상환", "提前还款", "提前還款" },
            ["Loan of {0} received."] = new[] { "Otrzymano pożyczkę: {0}.", "Kredit über {0} erhalten.", "Prêt de {0} reçu.", "Prestito di {0} ricevuto.", "Préstamo de {0} recibido.", "Empréstimo de {0} recebido.", "Получен кредит: {0}.", "{0} kredi alındı.", "{0}を借り入れました。", "{0} 대출을 받았습니다.", "已收到 {0} 贷款。", "已收到 {0} 貸款。" },
            ["Loan repaid. You're debt free!"] = new[] { "Pożyczka spłacona. Nie masz już długów!", "Kredit zurückgezahlt. Du bist schuldenfrei!", "Prêt remboursé. Vous n'avez plus de dettes !", "Prestito rimborsato. Sei senza debiti!", "Préstamo devuelto. ¡Ya no tienes deudas!", "Empréstimo quitado. Você está livre de dívidas!", "Кредит погашен. Долгов больше нет!", "Kredi ödendi. Artık borcun yok!", "ローンを完済しました。もう借金はありません！", "대출을 갚았습니다. 이제 빚이 없습니다!", "贷款已还清。你无债一身轻！", "貸款已還清。你無債一身輕！" },
            ["You get <b>{0}</b>, repay <b>{1}</b> - {2} a day."] = new[]
            {
                "Otrzymasz <b>{0}</b>, oddasz <b>{1}</b> - {2} dziennie.", "Du bekommst <b>{0}</b> und zahlst <b>{1}</b> zurück - {2} pro Tag.",
                "Vous recevez <b>{0}</b> et remboursez <b>{1}</b> - {2} par jour.", "Ricevi <b>{0}</b>, restituisci <b>{1}</b> - {2} al giorno.",
                "Recibes <b>{0}</b> y devuelves <b>{1}</b> - {2} al día.", "Você recebe <b>{0}</b> e paga <b>{1}</b> - {2} por dia.",
                "Вы получите <b>{0}</b>, вернёте <b>{1}</b> - {2} в день.", "<b>{0}</b> alırsın, <b>{1}</b> geri ödersin - günde {2}.",
                "<b>{0}</b>を受け取り、<b>{1}</b>を返済 - 1日あたり{2}。", "<b>{0}</b>을(를) 받고 <b>{1}</b>을(를) 갚습니다 - 하루 {2}.",
                "获得 <b>{0}</b>，偿还 <b>{1}</b> - 每天 {2}。", "獲得 <b>{0}</b>，償還 <b>{1}</b> - 每天 {2}。",
            },
            ["Balance: {0}"] = new[] { "Saldo: {0}", "Kontostand: {0}", "Solde : {0}", "Saldo: {0}", "Saldo: {0}", "Saldo: {0}", "Баланс: {0}", "Bakiye: {0}", "残高：{0}", "잔액: {0}", "余额：{0}", "餘額：{0}" },
            ["Rent: {0} a day"] = new[] { "Czynsz: {0} dziennie", "Miete: {0} pro Tag", "Loyer : {0} par jour", "Affitto: {0} al giorno", "Alquiler: {0} al día", "Aluguel: {0} por dia", "Аренда: {0} в день", "Kira: günde {0}", "家賃：1日{0}", "임대료: 하루 {0}", "租金：每天 {0}", "租金：每天 {0}" },
            ["Rent: off"] = new[] { "Czynsz: wyłączony", "Miete: aus", "Loyer : désactivé", "Affitto: disattivato", "Alquiler: desactivado", "Aluguel: desativado", "Аренда: выкл.", "Kira: kapalı", "家賃：なし", "임대료: 꺼짐", "租金：关闭", "租金：關閉" },
            ["Stars: {0}  -  loan limit {1}, interest {2}%  -  {3}"] = new[]
            {
                "Gwiazdki: {0}  -  limit pożyczki {1}, odsetki {2}%  -  {3}", "Sterne: {0}  -  Kreditlimit {1}, Zinsen {2} %  -  {3}",
                "Étoiles : {0}  -  plafond de prêt {1}, intérêts {2} %  -  {3}", "Stelle: {0}  -  limite prestito {1}, interessi {2}%  -  {3}",
                "Estrellas: {0}  -  límite de préstamo {1}, interés {2}%  -  {3}", "Estrelas: {0}  -  limite de empréstimo {1}, juros {2}%  -  {3}",
                "Звёзды: {0}  -  лимит кредита {1}, ставка {2}%  -  {3}", "Yıldız: {0}  -  kredi limiti {1}, faiz %{2}  -  {3}",
                "星：{0}  -  借入限度額 {1}、利息 {2}%  -  {3}", "별: {0}  -  대출 한도 {1}, 이자 {2}%  -  {3}",
                "星级：{0}  -  贷款上限 {1}，利率 {2}%  -  {3}", "星級：{0}  -  貸款上限 {1}，利率 {2}%  -  {3}",
            },
            ["Borrowed {0} at {1}%  -  owed <b>{2}</b> of {3}"] = new[]
            {
                "Pożyczono {0} na {1}%  -  do spłaty <b>{2}</b> z {3}", "Geliehen: {0} zu {1} %  -  offen <b>{2}</b> von {3}",
                "Emprunté : {0} à {1} %  -  reste <b>{2}</b> sur {3}", "Prestito di {0} al {1}%  -  da pagare <b>{2}</b> su {3}",
                "Prestado: {0} al {1}%  -  debes <b>{2}</b> de {3}", "Emprestado: {0} a {1}%  -  devendo <b>{2}</b> de {3}",
                "Взято {0} под {1}%  -  осталось <b>{2}</b> из {3}", "Borç: {0}, faiz %{1}  -  kalan <b>{2}</b> / {3}",
                "借入 {0}（利息 {1}%）  -  残り <b>{2}</b> / {3}", "대출 {0} (이자 {1}%)  -  남은 금액 <b>{2}</b> / {3}",
                "借款 {0}，利率 {1}%  -  尚欠 <b>{2}</b> / {3}", "借款 {0}，利率 {1}%  -  尚欠 <b>{2}</b> / {3}",
            },
            ["Installment: {0} a day  -  days paid: {1}/{2}"] = new[]
            {
                "Rata: {0} dziennie  -  spłacone dni: {1}/{2}", "Rate: {0} pro Tag  -  bezahlte Tage: {1}/{2}",
                "Échéance : {0} par jour  -  jours payés : {1}/{2}", "Rata: {0} al giorno  -  giorni pagati: {1}/{2}",
                "Cuota: {0} al día  -  días pagados: {1}/{2}", "Parcela: {0} por dia  -  dias pagos: {1}/{2}",
                "Платёж: {0} в день  -  оплачено дней: {1}/{2}", "Taksit: günde {0}  -  ödenen gün: {1}/{2}",
                "返済額：1日{0}  -  支払済み日数：{1}/{2}", "상환액: 하루 {0}  -  납부한 일수: {1}/{2}",
                "分期：每天 {0}  -  已还天数：{1}/{2}", "分期：每天 {0}  -  已還天數：{1}/{2}",
            },
            ["Rent paid:  {0}"] = new[] { "Zapłacony czynsz:  {0}", "Gezahlte Miete:  {0}", "Loyer payé :  {0}", "Affitto pagato:  {0}", "Alquiler pagado:  {0}", "Aluguel pago:  {0}", "Оплата аренды:  {0}", "Ödenen kira:  {0}", "支払った家賃：  {0}", "낸 임대료:  {0}", "已付租金：  {0}", "已付租金：  {0}" },
            ["Worker wages:  {0}"] = new[] { "Pensje pracowników:  {0}", "Löhne:  {0}", "Salaires :  {0}", "Stipendi:  {0}", "Sueldos:  {0}", "Salários:  {0}", "Зарплаты:  {0}", "Çalışan maaşları:  {0}", "従業員の給料：  {0}", "직원 급여:  {0}", "员工工资：  {0}", "員工薪資：  {0}" },
            ["Loan payments:  {0}"] = new[] { "Raty pożyczki:  {0}", "Kreditraten:  {0}", "Remboursements :  {0}", "Rate del prestito:  {0}", "Pagos del préstamo:  {0}", "Parcelas do empréstimo:  {0}", "Платежи по кредиту:  {0}", "Kredi ödemeleri:  {0}", "ローン返済：  {0}", "대출 상환:  {0}", "贷款还款：  {0}", "貸款還款：  {0}" },
            ["Loans received:  {0}"] = new[] { "Otrzymane pożyczki:  {0}", "Erhaltene Kredite:  {0}", "Prêts reçus :  {0}", "Prestiti ricevuti:  {0}", "Préstamos recibidos:  {0}", "Empréstimos recebidos:  {0}", "Полученные кредиты:  {0}", "Alınan krediler:  {0}", "借入金：  {0}", "받은 대출:  {0}", "收到的贷款：  {0}", "收到的貸款：  {0}" },
            ["Other income:  {0}"] = new[] { "Inne przychody:  {0}", "Sonstige Einnahmen:  {0}", "Autres revenus :  {0}", "Altre entrate:  {0}", "Otros ingresos:  {0}", "Outras receitas:  {0}", "Прочие доходы:  {0}", "Diğer gelirler:  {0}", "その他の収入：  {0}", "기타 수입:  {0}", "其他收入：  {0}", "其他收入：  {0}" },
            ["Other expenses:  {0}"] = new[] { "Inne wydatki:  {0}", "Sonstige Ausgaben:  {0}", "Autres dépenses :  {0}", "Altre spese:  {0}", "Otros gastos:  {0}", "Outras despesas:  {0}", "Прочие расходы:  {0}", "Diğer giderler:  {0}", "その他の支出：  {0}", "기타 지출:  {0}", "其他支出：  {0}", "其他支出：  {0}" },
            ["Net:  {0}"] = new[] { "Bilans:  {0}", "Saldo:  {0}", "Net :  {0}", "Netto:  {0}", "Neto:  {0}", "Líquido:  {0}", "Итого:  {0}", "Net:  {0}", "差引：  {0}", "순수익:  {0}", "净额：  {0}", "淨額：  {0}" },

            // ---- why a loan can't be taken / repaid
            ["No game loaded."] = new[] { "Nie wczytano gry.", "Kein Spiel geladen.", "Aucune partie chargée.", "Nessuna partita caricata.", "No hay ninguna partida cargada.", "Nenhum jogo carregado.", "Игра не загружена.", "Yüklü oyun yok.", "ゲームが読み込まれていません。", "불러온 게임이 없습니다.", "未加载游戏。", "未載入遊戲。" },
            ["Pay off your current loan first."] = new[] { "Najpierw spłać obecną pożyczkę.", "Zahle zuerst deinen aktuellen Kredit ab.", "Remboursez d'abord votre prêt en cours.", "Prima estingui il prestito attuale.", "Primero devuelve tu préstamo actual.", "Quite primeiro o seu empréstimo atual.", "Сначала погасите текущий кредит.", "Önce mevcut kredini öde.", "まず今のローンを返済してください。", "먼저 현재 대출을 갚으세요.", "请先还清当前贷款。", "請先還清目前的貸款。" },
            ["The bank doesn't lend to accounts in debt."] = new[] { "Bank nie pożycza kontom na minusie.", "Die Bank verleiht nichts an Konten im Minus.", "La banque ne prête pas aux comptes à découvert.", "La banca non presta ai conti in rosso.", "El banco no presta a cuentas en números rojos.", "O banco não empresta para contas no vermelho.", "Банк не выдаёт кредиты при отрицательном балансе.", "Banka eksi bakiyeli hesaplara kredi vermez.", "銀行は赤字の口座には貸し付けません。", "은행은 잔액이 마이너스인 계좌에 대출해 주지 않습니다.", "银行不向负债账户放贷。", "銀行不向負債帳戶放貸。" },
            ["Your limit is {0}."] = new[] { "Twój limit to {0}.", "Dein Limit beträgt {0}.", "Votre plafond est de {0}.", "Il tuo limite è {0}.", "Tu límite es {0}.", "Seu limite é {0}.", "Ваш лимит: {0}.", "Limitin: {0}.", "限度額は{0}です。", "한도는 {0}입니다.", "你的上限是 {0}。", "你的上限是 {0}。" },
            ["Term must be 1-{0} days."] = new[] { "Okres spłaty: od 1 do {0} dni.", "Die Laufzeit muss 1-{0} Tage betragen.", "La durée doit être de 1 à {0} jours.", "La durata deve essere di 1-{0} giorni.", "El plazo debe ser de 1 a {0} días.", "O prazo deve ser de 1 a {0} dias.", "Срок: от 1 до {0} дн.", "Vade 1-{0} gün olmalı.", "期間は1～{0}日にしてください。", "기간은 1~{0}일이어야 합니다.", "期限必须为 1-{0} 天。", "期限必須為 1-{0} 天。" },
            ["No active loan."] = new[] { "Brak aktywnej pożyczki.", "Kein laufender Kredit.", "Aucun prêt en cours.", "Nessun prestito attivo.", "No hay ningún préstamo activo.", "Nenhum empréstimo ativo.", "Нет активного кредита.", "Aktif kredi yok.", "返済中のローンはありません。", "진행 중인 대출이 없습니다.", "没有进行中的贷款。", "沒有進行中的貸款。" },
            ["Not enough money."] = new[] { "Za mało pieniędzy.", "Nicht genug Geld.", "Pas assez d'argent.", "Soldi insufficienti.", "No tienes suficiente dinero.", "Dinheiro insuficiente.", "Недостаточно денег.", "Yeterli para yok.", "お金が足りません。", "돈이 부족합니다.", "钱不够。", "錢不夠。" },

            // ---- daily popups
            ["Loan repaid early: {0}"] = new[] { "Pożyczka spłacona przed terminem: {0}", "Kredit vorzeitig zurückgezahlt: {0}", "Prêt remboursé en avance : {0}", "Prestito rimborsato in anticipo: {0}", "Préstamo devuelto antes de tiempo: {0}", "Empréstimo quitado antecipadamente: {0}", "Кредит погашен досрочно: {0}", "Kredi erken ödendi: {0}", "ローンを繰り上げ返済しました：{0}", "대출 조기 상환: {0}", "已提前还款：{0}", "已提前還款：{0}" },
            ["Rent paid: {0}"] = new[] { "Czynsz zapłacony: {0}", "Miete bezahlt: {0}", "Loyer payé : {0}", "Affitto pagato: {0}", "Alquiler pagado: {0}", "Aluguel pago: {0}", "Аренда оплачена: {0}", "Kira ödendi: {0}", "家賃を支払いました：{0}", "임대료 납부: {0}", "已付租金：{0}", "已付租金：{0}" },
            ["Rent of {0} left you in debt"] = new[] { "Czynsz ({0}) zepchnął cię na minus", "Die Miete von {0} hat dich ins Minus gebracht", "Le loyer de {0} vous a mis dans le rouge", "L'affitto di {0} ti ha mandato in rosso", "El alquiler de {0} te ha dejado en números rojos", "O aluguel de {0} deixou você no vermelho", "Аренда ({0}) увела вас в минус", "{0} kira seni eksiye düşürdü", "家賃{0}で赤字になりました", "임대료 {0} 때문에 잔액이 마이너스가 되었습니다", "支付 {0} 租金后你负债了", "支付 {0} 租金後你負債了" },
            ["Loan installment of {0} left you in debt"] = new[] { "Rata pożyczki ({0}) zepchnęła cię na minus", "Die Kreditrate von {0} hat dich ins Minus gebracht", "L'échéance de {0} vous a mis dans le rouge", "La rata del prestito di {0} ti ha mandato in rosso", "La cuota del préstamo de {0} te ha dejado en números rojos", "A parcela do empréstimo de {0} deixou você no vermelho", "Платёж по кредиту ({0}) увёл вас в минус", "{0} kredi taksiti seni eksiye düşürdü", "ローン返済{0}で赤字になりました", "대출 상환금 {0} 때문에 잔액이 마이너스가 되었습니다", "支付 {0} 贷款分期后你负债了", "支付 {0} 貸款分期後你負債了" },
            ["Final loan installment paid: {0}. Loan closed!"] = new[] { "Ostatnia rata zapłacona: {0}. Pożyczka spłacona!", "Letzte Kreditrate bezahlt: {0}. Kredit abbezahlt!", "Dernière échéance payée : {0}. Prêt soldé !", "Ultima rata pagata: {0}. Prestito estinto!", "Última cuota pagada: {0}. ¡Préstamo saldado!", "Última parcela paga: {0}. Empréstimo quitado!", "Последний платёж внесён: {0}. Кредит закрыт!", "Son kredi taksiti ödendi: {0}. Kredi kapandı!", "最終返済完了：{0}。ローン完済！", "마지막 대출 상환 완료: {0}. 대출 종료!", "已付最后一期：{0}。贷款还清！", "已付最後一期：{0}。貸款還清！" },
            ["Loan installment paid: {0} ({1}/{2})"] = new[] { "Rata pożyczki zapłacona: {0} ({1}/{2})", "Kreditrate bezahlt: {0} ({1}/{2})", "Échéance payée : {0} ({1}/{2})", "Rata del prestito pagata: {0} ({1}/{2})", "Cuota del préstamo pagada: {0} ({1}/{2})", "Parcela do empréstimo paga: {0} ({1}/{2})", "Платёж по кредиту внесён: {0} ({1}/{2})", "Kredi taksiti ödendi: {0} ({1}/{2})", "ローンを返済しました：{0}（{1}/{2}）", "대출 상환: {0} ({1}/{2})", "已付贷款分期：{0}（{1}/{2}）", "已付貸款分期：{0}（{1}/{2}）" },
            ["{0}! Reputation -{1}"] = new[] { "{0}! Reputacja -{1}", "{0}! Ruf -{1}", "{0} ! Réputation -{1}", "{0}! Reputazione -{1}", "¡{0}! Reputación -{1}", "{0}! Reputação -{1}", "{0}! Репутация -{1}", "{0}! İtibar -{1}", "{0}！評判 -{1}", "{0}! 평판 -{1}", "{0}！声誉 -{1}", "{0}！聲譽 -{1}" },
            ["{0}!"] = new[] { "{0}!", "{0}!", "{0} !", "{0}!", "¡{0}!", "{0}!", "{0}!", "{0}!", "{0}！", "{0}!", "{0}！", "{0}！" },
        };
    }
}
