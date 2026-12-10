namespace Halisaha.Application.Queries.Listings;

/// <summary>
/// Maskelenecek yaygın Türkçe ad ve soyadlar (karar 19-8), katlanmış biçimde (<see cref="ListingText.Fold"/>). Tam liste değil:
/// amaç en sık görülenleri yakalamak. Çözümlemeyi bozacak kelimeler bilerek dışarıda: gün adı "Cuma", "su", "ay", renkler
/// ("kara", "sarı" forma) ve "ışık" (ışıklı saha).
/// </summary>
internal static class TurkishNames
{
    private static readonly HashSet<string> Names = new(
        """
        abdullah abdurrahman acar adem ahmet ahmetcan aksoy aktas ali alp alper anil arda arslan aslan asli asya avci
        aydin ayhan aykut aylin ayse aytac azra bahar baran baris batuhan bekir berat berk berkay bilal bora bozkurt
        bulent bulut burak burcu buse busra cagri cakir can caner cansu celik cem cengiz ceren cetin cihan coskun
        cuneyt damla davut defne demir deniz derya didem dilek dogan dogukan duygu ebru ece eda efe ege ekrem ela elif
        emin emine emir emirhan emre enes engin eray ercan erdal erdem erdogan eren erhan erkan erkut ersin ertan
        ertugrul esin esra evren eymen eyup faruk fatih fatma ferhat fikret furkan gamze gazi gizem gokhan gorkem gul
        guler gulsen gunduz gunes gurhan gurkan hakan halil haluk hamza hande harun hasan hatice hayati hikmet hilmi
        hulya husamettin huseyin huseyincan ibrahim ilayda ilhan ilker ilyas ipek irem irfan ismail kaan kadir kamil
        kaplan karaca kaya kazim kemal kenan kerem keskin kilic koc koray korhan korkmaz kose kubilay kubra kursat
        kurt kuzey levent mahmut mehmet melih melis mert merve meryem mesut metin mikail mirac mithat muammer muhammed
        muhammet murat musa mustafa nazli necati necmi nevzat nihat nisa nur nuri oguz oguzhan okan oktay omer onder
        onur orhan osman oya ozan ozcan ozdemir ozer ozgur ozkan ozlem ozturk pinar polat poyraz rahmi ramazan rasim
        rauf recep resat riza sabri sadi sahin salih samet sami savas seckin seda sedat sefa selahattin selcuk selim
        selin semih sena senol sercan serdar serkan sevgi seyfi sezer sibel simsek sinan sinem sitki soner songul suat
        sukru suleyman sultan taha tahsin talha tamer taner tarik tas tayfun taylan tekin tevfik tolga tuba tugba tuna
        tunahan tuncay turan turgay ufuk ugur ulas umit umut unal vedat veli volkan yagmur yakup yalcin yasar yasemin
        yasin yavuz yener yigit yildirim yildiz yilmaz yuksel yunus yusuf zafer zehra zeki zeynep
        """.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries),
        StringComparer.Ordinal);

    public static bool Contains(string foldedWord) => Names.Contains(foldedWord);
}
