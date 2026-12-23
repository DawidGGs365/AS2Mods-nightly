using System.Collections.Generic;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// Translations for the shared <see cref="UnofficialUpdate.Loc"/>. Column order: pl, de, fr, it, es, pt-BR, ru, tr, ja, ko, zh-CN, zh-TW.
    /// Chat lines are what the player says to the worker (informal, like the game's own choices).
    /// Second-stage focus answers are the game's own work names, so they need no entry here.
    /// </summary>
    internal static class Strings
    {
        internal static Dictionary<string, string[]> Build() => new Dictionary<string, string[]>
        {
            ["Focus on one task"] = new[]
            {
                "Skup się na jednym zadaniu", "Konzentriere dich auf eine Aufgabe", "Concentre-toi sur une seule tâche",
                "Concentrati su un solo compito", "Céntrate en una sola tarea", "Foque em uma só tarefa",
                "Сосредоточься на одной задаче", "Tek bir işe odaklan", "ひとつの仕事に集中して", "한 가지 일에만 집중해",
                "专注于一项工作", "專注於一項工作",
            },
            ["Sure, which one?"] = new[]
            {
                "Jasne, na którym?", "Klar, auf welche?", "Bien sûr, laquelle ?", "Certo, quale?", "Claro, ¿cuál?",
                "Claro, qual?", "Конечно, на какой?", "Tabii, hangisine?", "いいよ、どれ？", "좋아, 어떤 일?",
                "好的，哪一项？", "好的，哪一項？",
            },
            ["Leave the dog here, please"] = new[]
            {
                "Zostaw psa tutaj, proszę", "Lass den Hund bitte hier", "Laisse le chien ici, s'il te plaît",
                "Lascia qui il cane, per favore", "Deja al perro aquí, por favor", "Deixe o cachorro aqui, por favor",
                "Оставь собаку здесь, пожалуйста", "Köpeği burada bırak lütfen", "犬はここに置いていって",
                "개는 여기 두고 가 줘", "请把狗留在这里", "請把狗留在這裡",
            },
            ["Go back to your usual work"] = new[]
            {
                "Wróć do swojej zwykłej pracy", "Mach wieder deine übliche Arbeit", "Reprends ton travail habituel",
                "Torna al tuo lavoro abituale", "Vuelve a tu trabajo habitual", "Volte ao seu trabalho de sempre",
                "Возвращайся к обычной работе", "Her zamanki işine dön", "いつもの仕事に戻って", "평소 하던 일로 돌아가",
                "回去做你平常的工作", "回去做你平常的工作",
            },
            ["Max level"] = new[]
            {
                "Maks. poziom", "Max. Stufe", "Niveau max", "Livello max", "Nivel máx.", "Nível máx.",
                "Макс. уровень", "Maks. seviye", "最大レベル", "최대 레벨", "已满级", "已滿級",
            },
            // Adoption notification: {0} animal kind, {1} its name, {2} adopter's name, {3} money, {4} reputation.
            ["{0} {1} has been successfully adopted by {2}.\nMoney earned: {3}, reputation earned: {4}"] = new[]
            {
                "{0} {1} – adopcja zakończona sukcesem, nowy opiekun: {2}.\nZarobione pieniądze: {3}, zdobyta reputacja: {4}",
                "{0} {1} wurde erfolgreich von {2} adoptiert.\nVerdientes Geld: {3}, erhaltener Ruf: {4}",
                "{0} {1} a été adopté avec succès par {2}.\nArgent gagné : {3}, réputation gagnée : {4}",
                "{0} {1} è stato adottato con successo da {2}.\nDenaro guadagnato: {3}, reputazione guadagnata: {4}",
                "{0} {1} ha sido adoptado con éxito por {2}.\nDinero ganado: {3}, reputación ganada: {4}",
                "{0} {1} foi adotado com sucesso por {2}.\nDinheiro ganho: {3}, reputação ganha: {4}",
                "{0} {1}: успешное усыновление, новый хозяин: {2}.\nЗаработано денег: {3}, получено репутации: {4}",
                "{0} {1}, {2} tarafından başarıyla sahiplenildi.\nKazanılan para: {3}, kazanılan itibar: {4}",
                "{0}「{1}」が{2}さんに無事引き取られました。\n獲得資金：{3}、獲得評判：{4}",
                "{0} {1}이(가) {2} 님에게 성공적으로 입양되었습니다.\n획득한 돈: {3}, 획득한 평판: {4}",
                "{0}{1}已被{2}成功领养。\n获得资金：{3}，获得声望：{4}",
                "{0}{1}已被{2}成功領養。\n獲得資金：{3}，獲得聲望：{4}",
            },
            ["Dog"] = new[] { "Pies", "Hund", "Chien", "Cane", "Perro", "Cachorro", "Собака", "Köpek", "犬", "개", "狗狗", "狗狗" },
            ["Puppy"] = new[] { "Szczeniak", "Welpe", "Chiot", "Cucciolo", "Cachorro", "Filhote", "Щенок", "Yavru köpek", "子犬", "강아지", "小狗", "小狗" },
            ["Cat"] = new[] { "Kot", "Katze", "Chat", "Gatto", "Gato", "Gato", "Кошка", "Kedi", "猫", "고양이", "猫咪", "貓咪" },
            ["Kitten"] = new[] { "Kociak", "Kätzchen", "Chaton", "Gattino", "Gatito", "Gatinho", "Котёнок", "Yavru kedi", "子猫", "아기 고양이", "小猫", "小貓" },
            ["Animal"] = new[] { "Zwierzę", "Tier", "Animal", "Animale", "Animal", "Animal", "Животное", "Hayvan", "動物", "동물", "动物", "動物" },
        };
    }
}
