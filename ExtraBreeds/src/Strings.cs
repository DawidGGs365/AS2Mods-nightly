using System.Collections.Generic;

namespace ExtraBreeds
{
    /// <summary>Breed names and encyclopedia descriptions. Column order: pl, de, fr, it, es, pt-BR, ru, tr, ja, ko, zh-CN, zh-TW.</summary>
    internal static class Strings
    {
        internal static Dictionary<string, string[]> Build() => new Dictionary<string, string[]>
        {
            ["Australian Shepherd"] = new[]
            {
                "Owczarek australijski", "Australian Shepherd", "Berger australien", "Pastore australiano",
                "Pastor australiano", "Pastor-australiano", "Австралийская овчарка", "Avustralya Çoban Köpeği",
                "オーストラリアン・シェパード", "오스트레일리안 셰퍼드", "澳大利亚牧羊犬", "澳洲牧羊犬",
            },
            ["The Australian Shepherd, despite its name, was developed in the United States as a herding dog. Known for their striking merle coats and often blue or odd-coloured eyes, they are clever, energetic and eager to work, but need plenty of exercise and things to do."] = new[]
            {
                "Owczarek australijski, wbrew swojej nazwie, został wyhodowany w Stanach Zjednoczonych jako pies pasterski. Słynie z efektownego umaszczenia merle i często niebieskich lub różnobarwnych oczu. Jest bystry, energiczny i chętny do pracy, ale potrzebuje dużo ruchu i zajęć.",
                "Der Australian Shepherd wurde trotz seines Namens in den USA als Hütehund gezüchtet. Er ist bekannt für sein auffälliges Merle-Fell und oft blaue oder verschiedenfarbige Augen. Er ist klug, energiegeladen und arbeitswillig, braucht aber viel Bewegung und Beschäftigung.",
                "Malgré son nom, le Berger australien a été développé aux États-Unis comme chien de troupeau. Connu pour sa superbe robe merle et ses yeux souvent bleus ou vairons, il est intelligent, énergique et travailleur, mais a besoin de beaucoup d'exercice et d'occupations.",
                "Il Pastore australiano, nonostante il nome, è stato selezionato negli Stati Uniti come cane da pastore. Noto per il suo vistoso mantello merle e per gli occhi spesso azzurri o di colori diversi, è intelligente, energico e desideroso di lavorare, ma ha bisogno di molto esercizio e di attività.",
                "El pastor australiano, a pesar de su nombre, se desarrolló en Estados Unidos como perro pastor. Conocido por su llamativo pelaje merle y sus ojos a menudo azules o de distinto color, es listo, enérgico y trabajador, pero necesita mucho ejercicio y actividad.",
                "O Pastor-australiano, apesar do nome, foi desenvolvido nos Estados Unidos como cão pastor. Conhecido pela marcante pelagem merle e pelos olhos muitas vezes azuis ou de cores diferentes, é esperto, cheio de energia e adora trabalhar, mas precisa de muito exercício e atividades.",
                "Австралийская овчарка, вопреки названию, была выведена в США как пастушья собака. Она известна эффектным мраморным окрасом и часто голубыми или разноцветными глазами. Эти собаки умны, энергичны и любят работать, но нуждаются в больших нагрузках и занятиях.",
                "Avustralya Çoban Köpeği, adına rağmen Amerika Birleşik Devletleri'nde bir çoban köpeği olarak geliştirilmiştir. Göz alıcı merle tüyleri ve genellikle mavi ya da farklı renkteki gözleriyle tanınır. Zeki, enerjik ve çalışmaya isteklidirler, ancak bol bol egzersize ve uğraşa ihtiyaç duyarlar.",
                "オーストラリアン・シェパードは、その名前に反してアメリカで牧羊犬として作られた犬種です。目を引くマール模様の被毛と、青い瞳やオッドアイが多いことで知られています。賢く活発で働き者ですが、たくさんの運動とやることが必要です。",
                "오스트레일리안 셰퍼드는 이름과 달리 미국에서 목양견으로 개량된 견종입니다. 눈에 띄는 멀 무늬 털과 푸른 눈이나 서로 다른 색의 눈을 가진 경우가 많은 것으로 유명합니다. 영리하고 활기차며 일하기를 좋아하지만, 충분한 운동과 할 일이 필요합니다.",
                "澳大利亚牧羊犬虽然名字里有“澳大利亚”，却是在美国培育的牧羊犬。它们以醒目的陨石色被毛和常见的蓝眼睛或异色瞳著称，聪明、精力充沛、热爱工作，但需要大量运动和事情可做。",
                "澳洲牧羊犬雖然名字裡有「澳洲」，卻是在美國培育的牧羊犬。牠們以醒目的隕石色被毛和常見的藍眼睛或異色瞳著稱，聰明、精力充沛、熱愛工作，但需要大量運動和事情可做。",
            },
        };
    }
}
