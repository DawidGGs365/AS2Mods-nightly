using System.Collections.Generic;

namespace UnofficialUpdate.AutosaveTools
{
    /// <summary>Translations for the shared <see cref="UnofficialUpdate.Loc"/>. Column order: pl, de, fr, it, es, pt-BR, ru, tr, ja, ko, zh-CN, zh-TW.</summary>
    internal static class Strings
    {
        internal static Dictionary<string, string[]> Build() => new Dictionary<string, string[]>
        {
            ["All changes will be saved automatically."] = new[]
            {
                "Wszystkie zmiany zostaną zapisane automatycznie.", "Alle Änderungen werden automatisch gespeichert.",
                "Toutes les modifications seront enregistrées automatiquement.", "Tutte le modifiche verranno salvate automaticamente.",
                "Todos los cambios se guardarán automáticamente.", "Todas as alterações serão salvas automaticamente.",
                "Все изменения будут сохранены автоматически.", "Tüm değişiklikler otomatik olarak kaydedilecek.",
                "すべての変更は自動的に保存されます。", "모든 변경 사항이 자동으로 저장됩니다.", "所有更改将自动保存。", "所有變更將自動儲存。",
            },
            ["You're currently in a multiplayer game. Autosave unavailable."] = new[]
            {
                "Jesteś obecnie w grze wieloosobowej. Autozapis niedostępny.", "Du bist derzeit in einem Mehrspielerspiel. Autospeichern nicht verfügbar.",
                "Vous êtes actuellement dans une partie multijoueur. Sauvegarde automatique indisponible.", "Sei attualmente in una partita multigiocatore. Salvataggio automatico non disponibile.",
                "Actualmente estás en una partida multijugador. Guardado automático no disponible.", "Você está em uma partida multijogador no momento. Salvamento automático indisponível.",
                "Вы сейчас в многопользовательской игре. Автосохранение недоступно.", "Şu anda çok oyunculu bir oyundasınız. Otomatik kayıt kullanılamıyor.",
                "現在マルチプレイ中です。オートセーブは利用できません。", "현재 멀티플레이 게임 중입니다. 자동 저장을 사용할 수 없습니다.",
                "你目前处于多人游戏中。自动存档不可用。", "你目前處於多人遊戲中。自動存檔不可用。",
            },
            ["Couldn't save the game"] = new[]
            {
                "Nie udało się zapisać gry", "Spiel konnte nicht gespeichert werden", "Impossible d'enregistrer la partie",
                "Impossibile salvare la partita", "No se pudo guardar la partida", "Não foi possível salvar o jogo",
                "Не удалось сохранить игру", "Oyun kaydedilemedi", "ゲームを保存できませんでした", "게임을 저장할 수 없습니다",
                "无法保存游戏", "無法儲存遊戲",
            },
        };
    }
}
