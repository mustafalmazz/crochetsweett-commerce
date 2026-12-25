namespace CrochetSweett.Application.Shopping;

/// <summary>
/// Türkiye'nin 81 ili ve 973 ilçesi (teslimat adresi için). Kaynak: 2025 nüfuslu iki açık il/ilçe tablosu (birbirinin aynı);
/// 65 il PTT posta kodu sorgusuyla da karşılaştırıldı (2026-12-25). Yeni il ya da ilçe kurulursa burası elle güncellenir.
/// Merkez ilçe listenin başındadır, diğerleri Türk alfabesine göre sıralıdır.
/// </summary>
public static class TurkishProvinces
{
    public static readonly IReadOnlyList<TurkishProvince> All =
    [
        new("Adana", "Aladağ, Ceyhan, Çukurova, Feke, İmamoğlu, Karaisalı, Karataş, Kozan, Pozantı, Saimbeyli, Sarıçam, Seyhan, Tufanbeyli, Yumurtalık, Yüreğir"),
        new("Adıyaman", "Merkez, Besni, Çelikhan, Gerger, Gölbaşı, Kahta, Samsat, Sincik, Tut"),
        new("Afyonkarahisar", "Merkez, Başmakçı, Bayat, Bolvadin, Çay, Çobanlar, Dazkırı, Dinar, Emirdağ, Evciler, Hocalar, İhsaniye, İscehisar, Kızılören, Sandıklı, Sinanpaşa, Sultandağı, Şuhut"),
        new("Ağrı", "Merkez, Diyadin, Doğubayazıt, Eleşkirt, Hamur, Patnos, Taşlıçay, Tutak"),
        new("Aksaray", "Merkez, Ağaçören, Eskil, Gülağaç, Güzelyurt, Ortaköy, Sarıyahşi, Sultanhanı"),
        new("Amasya", "Merkez, Göynücek, Gümüşhacıköy, Hamamözü, Merzifon, Suluova, Taşova"),
        new("Ankara", "Akyurt, Altındağ, Ayaş, Bala, Beypazarı, Çamlıdere, Çankaya, Çubuk, Elmadağ, Etimesgut, Evren, Gölbaşı, Güdül, Haymana, Kahramankazan, Kalecik, Keçiören, Kızılcahamam, Mamak, Nallıhan, Polatlı, Pursaklar, Sincan, Şereflikoçhisar, Yenimahalle"),
        new("Antalya", "Akseki, Aksu, Alanya, Demre, Döşemealtı, Elmalı, Finike, Gazipaşa, Gündoğmuş, İbradı, Kaş, Kemer, Kepez, Konyaaltı, Korkuteli, Kumluca, Manavgat, Muratpaşa, Serik"),
        new("Ardahan", "Merkez, Çıldır, Damal, Göle, Hanak, Posof"),
        new("Artvin", "Merkez, Ardanuç, Arhavi, Borçka, Hopa, Kemalpaşa, Murgul, Şavşat, Yusufeli"),
        new("Aydın", "Bozdoğan, Buharkent, Çine, Didim, Efeler, Germencik, İncirliova, Karacasu, Karpuzlu, Koçarlı, Köşk, Kuşadası, Kuyucak, Nazilli, Söke, Sultanhisar, Yenipazar"),
        new("Balıkesir", "Altıeylül, Ayvalık, Balya, Bandırma, Bigadiç, Burhaniye, Dursunbey, Edremit, Erdek, Gömeç, Gönen, Havran, İvrindi, Karesi, Kepsut, Manyas, Marmara, Savaştepe, Sındırgı, Susurluk"),
        new("Bartın", "Merkez, Amasra, Kurucaşile, Ulus"),
        new("Batman", "Merkez, Beşiri, Gercüş, Hasankeyf, Kozluk, Sason"),
        new("Bayburt", "Merkez, Aydıntepe, Demirözü"),
        new("Bilecik", "Merkez, Bozüyük, Gölpazarı, İnhisar, Osmaneli, Pazaryeri, Söğüt, Yenipazar"),
        new("Bingöl", "Merkez, Adaklı, Genç, Karlıova, Kiğı, Solhan, Yayladere, Yedisu"),
        new("Bitlis", "Merkez, Adilcevaz, Ahlat, Güroymak, Hizan, Mutki, Tatvan"),
        new("Bolu", "Merkez, Dörtdivan, Gerede, Göynük, Kıbrıscık, Mengen, Mudurnu, Seben, Yeniçağa"),
        new("Burdur", "Merkez, Ağlasun, Altınyayla, Bucak, Çavdır, Çeltikçi, Gölhisar, Karamanlı, Kemer, Tefenni, Yeşilova"),
        new("Bursa", "Büyükorhan, Gemlik, Gürsu, Harmancık, İnegöl, İznik, Karacabey, Keles, Kestel, Mudanya, Mustafakemalpaşa, Nilüfer, Orhaneli, Orhangazi, Osmangazi, Yenişehir, Yıldırım"),
        new("Çanakkale", "Merkez, Ayvacık, Bayramiç, Biga, Bozcaada, Çan, Eceabat, Ezine, Gelibolu, Gökçeada, Lapseki, Yenice"),
        new("Çankırı", "Merkez, Atkaracalar, Bayramören, Çerkeş, Eldivan, Ilgaz, Kızılırmak, Korgun, Kurşunlu, Orta, Şabanözü, Yapraklı"),
        new("Çorum", "Merkez, Alaca, Bayat, Boğazkale, Dodurga, İskilip, Kargı, Laçin, Mecitözü, Oğuzlar, Ortaköy, Osmancık, Sungurlu, Uğurludağ"),
        new("Denizli", "Acıpayam, Babadağ, Baklan, Bekilli, Beyağaç, Bozkurt, Buldan, Çal, Çameli, Çardak, Çivril, Güney, Honaz, Kale, Merkezefendi, Pamukkale, Sarayköy, Serinhisar, Tavas"),
        new("Diyarbakır", "Bağlar, Bismil, Çermik, Çınar, Çüngüş, Dicle, Eğil, Ergani, Hani, Hazro, Kayapınar, Kocaköy, Kulp, Lice, Silvan, Sur, Yenişehir"),
        new("Düzce", "Merkez, Akçakoca, Cumayeri, Çilimli, Gölyaka, Gümüşova, Kaynaşlı, Yığılca"),
        new("Edirne", "Merkez, Enez, Havsa, İpsala, Keşan, Lalapaşa, Meriç, Süloğlu, Uzunköprü"),
        new("Elazığ", "Merkez, Ağın, Alacakaya, Arıcak, Baskil, Karakoçan, Keban, Kovancılar, Maden, Palu, Sivrice"),
        new("Erzincan", "Merkez, Çayırlı, İliç, Kemah, Kemaliye, Otlukbeli, Refahiye, Tercan, Üzümlü"),
        new("Erzurum", "Aşkale, Aziziye, Çat, Hınıs, Horasan, İspir, Karaçoban, Karayazı, Köprüköy, Narman, Oltu, Olur, Palandöken, Pasinler, Pazaryolu, Şenkaya, Tekman, Tortum, Uzundere, Yakutiye"),
        new("Eskişehir", "Alpu, Beylikova, Çifteler, Günyüzü, Han, İnönü, Mahmudiye, Mihalgazi, Mihalıççık, Odunpazarı, Sarıcakaya, Seyitgazi, Sivrihisar, Tepebaşı"),
        new("Gaziantep", "Araban, İslahiye, Karkamış, Nizip, Nurdağı, Oğuzeli, Şahinbey, Şehitkamil, Yavuzeli"),
        new("Giresun", "Merkez, Alucra, Bulancak, Çamoluk, Çanakçı, Dereli, Doğankent, Espiye, Eynesil, Görele, Güce, Keşap, Piraziz, Şebinkarahisar, Tirebolu, Yağlıdere"),
        new("Gümüşhane", "Merkez, Kelkit, Köse, Kürtün, Şiran, Torul"),
        new("Hakkari", "Merkez, Çukurca, Derecik, Şemdinli, Yüksekova"),
        new("Hatay", "Altınözü, Antakya, Arsuz, Belen, Defne, Dörtyol, Erzin, Hassa, İskenderun, Kırıkhan, Kumlu, Payas, Reyhanlı, Samandağ, Yayladağı"),
        new("Iğdır", "Merkez, Aralık, Karakoyunlu, Tuzluca"),
        new("Isparta", "Merkez, Aksu, Atabey, Eğirdir, Gelendost, Gönen, Keçiborlu, Senirkent, Sütçüler, Şarkikaraağaç, Uluborlu, Yalvaç, Yenişarbademli"),
        new("İstanbul", "Adalar, Arnavutköy, Ataşehir, Avcılar, Bağcılar, Bahçelievler, Bakırköy, Başakşehir, Bayrampaşa, Beşiktaş, Beykoz, Beylikdüzü, Beyoğlu, Büyükçekmece, Çatalca, Çekmeköy, Esenler, Esenyurt, Eyüpsultan, Fatih, Gaziosmanpaşa, Güngören, Kadıköy, Kâğıthane, Kartal, Küçükçekmece, Maltepe, Pendik, Sancaktepe, Sarıyer, Silivri, Sultanbeyli, Sultangazi, Şile, Şişli, Tuzla, Ümraniye, Üsküdar, Zeytinburnu"),
        new("İzmir", "Aliağa, Balçova, Bayındır, Bayraklı, Bergama, Beydağ, Bornova, Buca, Çeşme, Çiğli, Dikili, Foça, Gaziemir, Güzelbahçe, Karabağlar, Karaburun, Karşıyaka, Kemalpaşa, Kınık, Kiraz, Konak, Menderes, Menemen, Narlıdere, Ödemiş, Seferihisar, Selçuk, Tire, Torbalı, Urla"),
        new("Kahramanmaraş", "Afşin, Andırın, Çağlayancerit, Dulkadiroğlu, Ekinözü, Elbistan, Göksun, Nurhak, Onikişubat, Pazarcık, Türkoğlu"),
        new("Karabük", "Merkez, Eflani, Eskipazar, Ovacık, Safranbolu, Yenice"),
        new("Karaman", "Merkez, Ayrancı, Başyayla, Ermenek, Kazımkarabekir, Sarıveliler"),
        new("Kars", "Merkez, Akyaka, Arpaçay, Digor, Kağızman, Sarıkamış, Selim, Susuz"),
        new("Kastamonu", "Merkez, Abana, Ağlı, Araç, Azdavay, Bozkurt, Cide, Çatalzeytin, Daday, Devrekani, Doğanyurt, Hanönü, İhsangazi, İnebolu, Küre, Pınarbaşı, Seydiler, Şenpazar, Taşköprü, Tosya"),
        new("Kayseri", "Akkışla, Bünyan, Develi, Felahiye, Hacılar, İncesu, Kocasinan, Melikgazi, Özvatan, Pınarbaşı, Sarıoğlan, Sarız, Talas, Tomarza, Yahyalı, Yeşilhisar"),
        new("Kırıkkale", "Merkez, Bahşılı, Balışeyh, Çelebi, Delice, Karakeçili, Keskin, Sulakyurt, Yahşihan"),
        new("Kırklareli", "Merkez, Babaeski, Demirköy, Kofçaz, Lüleburgaz, Pehlivanköy, Pınarhisar, Vize"),
        new("Kırşehir", "Merkez, Akçakent, Akpınar, Boztepe, Çiçekdağı, Kaman, Mucur"),
        new("Kilis", "Merkez, Elbeyli, Musabeyli, Polateli"),
        new("Kocaeli", "Başiskele, Çayırova, Darıca, Derince, Dilovası, Gebze, Gölcük, İzmit, Kandıra, Karamürsel, Kartepe, Körfez"),
        new("Konya", "Ahırlı, Akören, Akşehir, Altınekin, Beyşehir, Bozkır, Cihanbeyli, Çeltik, Çumra, Derbent, Derebucak, Doğanhisar, Emirgazi, Ereğli, Güneysınır, Hadim, Halkapınar, Hüyük, Ilgın, Kadınhanı, Karapınar, Karatay, Kulu, Meram, Sarayönü, Selçuklu, Seydişehir, Taşkent, Tuzlukçu, Yalıhüyük, Yunak"),
        new("Kütahya", "Merkez, Altıntaş, Aslanapa, Çavdarhisar, Domaniç, Dumlupınar, Emet, Gediz, Hisarcık, Pazarlar, Simav, Şaphane, Tavşanlı"),
        new("Malatya", "Akçadağ, Arapgir, Arguvan, Battalgazi, Darende, Doğanşehir, Doğanyol, Hekimhan, Kale, Kuluncak, Pütürge, Yazıhan, Yeşilyurt"),
        new("Manisa", "Ahmetli, Akhisar, Alaşehir, Demirci, Gölmarmara, Gördes, Kırkağaç, Köprübaşı, Kula, Salihli, Sarıgöl, Saruhanlı, Selendi, Soma, Şehzadeler, Turgutlu, Yunusemre"),
        new("Mardin", "Artuklu, Dargeçit, Derik, Kızıltepe, Mazıdağı, Midyat, Nusaybin, Ömerli, Savur, Yeşilli"),
        new("Mersin", "Akdeniz, Anamur, Aydıncık, Bozyazı, Çamlıyayla, Erdemli, Gülnar, Mezitli, Mut, Silifke, Tarsus, Toroslar, Yenişehir"),
        new("Muğla", "Bodrum, Dalaman, Datça, Fethiye, Kavaklıdere, Köyceğiz, Marmaris, Menteşe, Milas, Ortaca, Seydikemer, Ula, Yatağan"),
        new("Muş", "Merkez, Bulanık, Hasköy, Korkut, Malazgirt, Varto"),
        new("Nevşehir", "Merkez, Acıgöl, Avanos, Derinkuyu, Gülşehir, Hacıbektaş, Kozaklı, Ürgüp"),
        new("Niğde", "Merkez, Altunhisar, Bor, Çamardı, Çiftlik, Ulukışla"),
        new("Ordu", "Akkuş, Altınordu, Aybastı, Çamaş, Çatalpınar, Çaybaşı, Fatsa, Gölköy, Gülyalı, Gürgentepe, İkizce, Kabadüz, Kabataş, Korgan, Kumru, Mesudiye, Perşembe, Ulubey, Ünye"),
        new("Osmaniye", "Merkez, Bahçe, Düziçi, Hasanbeyli, Kadirli, Sumbas, Toprakkale"),
        new("Rize", "Merkez, Ardeşen, Çamlıhemşin, Çayeli, Derepazarı, Fındıklı, Güneysu, Hemşin, İkizdere, İyidere, Kalkandere, Pazar"),
        new("Sakarya", "Adapazarı, Akyazı, Arifiye, Erenler, Ferizli, Geyve, Hendek, Karapürçek, Karasu, Kaynarca, Kocaali, Pamukova, Sapanca, Serdivan, Söğütlü, Taraklı"),
        new("Samsun", "19 Mayıs, Alaçam, Asarcık, Atakum, Ayvacık, Bafra, Canik, Çarşamba, Havza, İlkadım, Kavak, Ladik, Salıpazarı, Tekkeköy, Terme, Vezirköprü, Yakakent"),
        new("Siirt", "Merkez, Baykan, Eruh, Kurtalan, Pervari, Şirvan, Tillo"),
        new("Sinop", "Merkez, Ayancık, Boyabat, Dikmen, Durağan, Erfelek, Gerze, Saraydüzü, Türkeli"),
        new("Sivas", "Merkez, Akıncılar, Altınyayla, Divriği, Doğanşar, Gemerek, Gölova, Gürün, Hafik, İmranlı, Kangal, Koyulhisar, Suşehri, Şarkışla, Ulaş, Yıldızeli, Zara"),
        new("Şanlıurfa", "Akçakale, Birecik, Bozova, Ceylanpınar, Eyyübiye, Halfeti, Haliliye, Harran, Hilvan, Karaköprü, Siverek, Suruç, Viranşehir"),
        new("Şırnak", "Merkez, Beytüşşebap, Cizre, Güçlükonak, İdil, Silopi, Uludere"),
        new("Tekirdağ", "Çerkezköy, Çorlu, Ergene, Hayrabolu, Kapaklı, Malkara, Marmaraereğlisi, Muratlı, Saray, Süleymanpaşa, Şarköy"),
        new("Tokat", "Merkez, Almus, Artova, Başçiftlik, Erbaa, Niksar, Pazar, Reşadiye, Sulusaray, Turhal, Yeşilyurt, Zile"),
        new("Trabzon", "Akçaabat, Araklı, Arsin, Beşikdüzü, Çarşıbaşı, Çaykara, Dernekpazarı, Düzköy, Hayrat, Köprübaşı, Maçka, Of, Ortahisar, Sürmene, Şalpazarı, Tonya, Vakfıkebir, Yomra"),
        new("Tunceli", "Merkez, Çemişgezek, Hozat, Mazgirt, Nazımiye, Ovacık, Pertek, Pülümür"),
        new("Uşak", "Merkez, Banaz, Eşme, Karahallı, Sivaslı, Ulubey"),
        new("Van", "Bahçesaray, Başkale, Çaldıran, Çatak, Edremit, Erciş, Gevaş, Gürpınar, İpekyolu, Muradiye, Özalp, Saray, Tuşba"),
        new("Yalova", "Merkez, Altınova, Armutlu, Çınarcık, Çiftlikköy, Termal"),
        new("Yozgat", "Merkez, Akdağmadeni, Aydıncık, Boğazlıyan, Çandır, Çayıralan, Çekerek, Kadışehri, Saraykent, Sarıkaya, Sorgun, Şefaatli, Yenifakılı, Yerköy"),
        new("Zonguldak", "Merkez, Alaplı, Çaycuma, Devrek, Ereğli, Gökçebey, Kilimli, Kozlu"),
    ];

    /// <summary>Yazım farkına bakmaz: "istanbul", "Istanbul" ve "İSTANBUL" aynı ili bulur.</summary>
    public static TurkishProvince? Find(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : All.FirstOrDefault(p => PlaceNames.Same(p.Name, name));
}

public sealed record TurkishProvince
{
    internal TurkishProvince(string name, string districts)
    {
        Name = name;
        Districts = districts.Split(", ");
    }

    public string Name { get; }

    public IReadOnlyList<string> Districts { get; }

    /// <summary>İlçenin listedeki yazımı; bu ilde yoksa null.</summary>
    public string? FindDistrict(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : Districts.FirstOrDefault(d => PlaceNames.Same(d, name));
}
