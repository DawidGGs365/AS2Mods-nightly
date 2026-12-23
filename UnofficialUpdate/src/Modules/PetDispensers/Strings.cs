using System.Collections.Generic;

namespace UnofficialUpdate.PetDispensers
{
    /// <summary>Shop names and descriptions. Column order: pl, de, fr, it, es, pt-BR, ru, tr, ja, ko, zh-CN, zh-TW.</summary>
    internal static class Strings
    {
        internal static Dictionary<string, string[]> Build() => new Dictionary<string, string[]>
        {
            ["Automatic Water Dispenser"] = new[]
            {
                "Automatyczne poidło", "Automatischer Wasserspender", "Distributeur d'eau automatique", "Distributore d'acqua automatico",
                "Dispensador de agua automático", "Bebedouro automático", "Автоматическая поилка", "Otomatik Su Dağıtıcı",
                "自動給水器", "자동 급수기", "自动饮水器", "自動飲水器",
            },
            ["Automatic Food Dispenser"] = new[]
            {
                "Automatyczny podajnik karmy", "Automatischer Futterspender", "Distributeur de nourriture automatique", "Distributore di cibo automatico",
                "Dispensador de comida automático", "Comedouro automático", "Автоматическая кормушка", "Otomatik Mama Dağıtıcı",
                "自動給餌器", "자동 급식기", "自动喂食器", "自動餵食器",
            },
            ["The automatic water dispenser from the first shelter: a bowl with a big built-in water tank. Holds about four bowls' worth of water, so your pets stay hydrated for much longer between refills. Refill it with water bottles, just like a normal bowl."] = new[]
            {
                "Automatyczne poidło z pierwszego schroniska: miska z dużym wbudowanym zbiornikiem na wodę. Mieści około czterech misek wody, więc twoje zwierzaki dużo dłużej pozostają nawodnione między uzupełnieniami. Napełniaj je butelkami z wodą, tak jak zwykłą miskę.",
                "Der automatische Wasserspender aus dem ersten Tierheim: ein Napf mit großem eingebautem Wassertank. Er fasst etwa vier Näpfe Wasser, sodass deine Tiere zwischen dem Nachfüllen viel länger versorgt sind. Fülle ihn mit Wasserflaschen auf, genau wie einen normalen Napf.",
                "Le distributeur d'eau automatique du premier refuge : une gamelle avec un grand réservoir d'eau intégré. Il contient environ quatre gamelles d'eau, vos animaux restent donc hydratés bien plus longtemps entre deux remplissages. Remplissez-le avec des bouteilles d'eau, comme une gamelle normale.",
                "Il distributore d'acqua automatico del primo rifugio: una ciotola con un grande serbatoio d'acqua integrato. Contiene circa quattro ciotole d'acqua, così i tuoi animali restano idratati molto più a lungo tra un rifornimento e l'altro. Riempilo con le bottiglie d'acqua, proprio come una ciotola normale.",
                "El dispensador de agua automático del primer refugio: un cuenco con un gran depósito de agua integrado. Contiene unos cuatro cuencos de agua, así que tus mascotas se mantienen hidratadas mucho más tiempo entre recargas. Rellénalo con botellas de agua, igual que un cuenco normal.",
                "O bebedouro automático do primeiro abrigo: uma tigela com um grande reservatório de água embutido. Comporta cerca de quatro tigelas de água, então seus animais ficam hidratados por muito mais tempo entre as recargas. Reabasteça com garrafas de água, como uma tigela comum.",
                "Автоматическая поилка из первого приюта: миска с большим встроенным баком для воды. Вмещает примерно четыре миски воды, поэтому питомцы гораздо дольше не испытывают жажды между пополнениями. Наполняйте её бутылками с водой, как обычную миску.",
                "İlk barınaktaki otomatik su dağıtıcı: büyük bir dahili su deposu olan bir kap. Yaklaşık dört kap su alır, böylece hayvanların iki dolum arasında çok daha uzun süre susuz kalmaz. Normal bir kap gibi su şişeleriyle doldur.",
                "最初の保護施設にあった自動給水器：大きな給水タンクを内蔵したボウルです。ボウル約4杯分の水が入るので、補充の間隔が長くても動物たちは水分を保てます。普通のボウルと同じように、水のボトルで補充してください。",
                "첫 번째 보호소의 자동 급수기: 큰 물탱크가 내장된 그릇입니다. 그릇 약 4개 분량의 물이 들어가서, 다시 채울 때까지 동물들이 훨씬 오랫동안 수분을 유지합니다. 일반 그릇처럼 물병으로 채워 주세요.",
                "来自第一家收容所的自动饮水器：一个内置大水箱的碗。可容纳约四碗水，让你的宠物在两次补充之间保持水分的时间长得多。像普通的碗一样，用水瓶加满即可。",
                "來自第一間收容所的自動飲水器：一個內建大水箱的碗。可容納約四碗水，讓你的寵物在兩次補充之間保持水分的時間長得多。像普通的碗一樣，用水瓶加滿即可。",
            },
            ["The automatic food dispenser from the first shelter: a bowl with a big built-in food hopper. Holds about four bowls' worth of food, so your pets stay fed for much longer between refills. Refill it with any food, just like a normal bowl."] = new[]
            {
                "Automatyczny podajnik karmy z pierwszego schroniska: miska z dużym wbudowanym zasobnikiem na karmę. Mieści około czterech misek karmy, więc twoje zwierzaki dużo dłużej pozostają najedzone między uzupełnieniami. Napełniaj go dowolną karmą, tak jak zwykłą miskę.",
                "Der automatische Futterspender aus dem ersten Tierheim: ein Napf mit großem eingebautem Futterbehälter. Er fasst etwa vier Näpfe Futter, sodass deine Tiere zwischen dem Nachfüllen viel länger satt bleiben. Fülle ihn mit beliebigem Futter auf, genau wie einen normalen Napf.",
                "Le distributeur de nourriture automatique du premier refuge : une gamelle avec une grande réserve de nourriture intégrée. Il contient environ quatre gamelles de nourriture, vos animaux restent donc rassasiés bien plus longtemps entre deux remplissages. Remplissez-le avec n'importe quelle nourriture, comme une gamelle normale.",
                "Il distributore di cibo automatico del primo rifugio: una ciotola con un grande contenitore per il cibo integrato. Contiene circa quattro ciotole di cibo, così i tuoi animali restano sazi molto più a lungo tra un rifornimento e l'altro. Riempilo con qualsiasi cibo, proprio come una ciotola normale.",
                "El dispensador de comida automático del primer refugio: un cuenco con una gran tolva de comida integrada. Contiene unos cuatro cuencos de comida, así que tus mascotas se mantienen alimentadas mucho más tiempo entre recargas. Rellénalo con cualquier comida, igual que un cuenco normal.",
                "O comedouro automático do primeiro abrigo: uma tigela com um grande reservatório de comida embutido. Comporta cerca de quatro tigelas de comida, então seus animais ficam alimentados por muito mais tempo entre as recargas. Reabasteça com qualquer comida, como uma tigela comum.",
                "Автоматическая кормушка из первого приюта: миска с большим встроенным бункером для корма. Вмещает примерно четыре миски корма, поэтому питомцы гораздо дольше остаются сытыми между пополнениями. Наполняйте её любым кормом, как обычную миску.",
                "İlk barınaktaki otomatik mama dağıtıcı: büyük bir dahili mama haznesi olan bir kap. Yaklaşık dört kap mama alır, böylece hayvanların iki dolum arasında çok daha uzun süre tok kalır. Normal bir kap gibi herhangi bir mamayla doldur.",
                "最初の保護施設にあった自動給餌器：大きなフードタンクを内蔵したボウルです。ボウル約4杯分のフードが入るので、補充の間隔が長くても動物たちはお腹を空かせません。普通のボウルと同じように、どんなフードでも補充できます。",
                "첫 번째 보호소의 자동 급식기: 큰 사료 통이 내장된 그릇입니다. 그릇 약 4개 분량의 사료가 들어가서, 다시 채울 때까지 동물들이 훨씬 오랫동안 배부르게 지냅니다. 일반 그릇처럼 아무 사료로나 채워 주세요.",
                "来自第一家收容所的自动喂食器：一个内置大粮仓的碗。可容纳约四碗食物，让你的宠物在两次补充之间饱腹的时间长得多。像普通的碗一样，用任何食物加满即可。",
                "來自第一間收容所的自動餵食器：一個內建大糧倉的碗。可容納約四碗食物，讓你的寵物在兩次補充之間飽腹的時間長得多。像普通的碗一樣，用任何食物加滿即可。",
            },
        };
    }
}
