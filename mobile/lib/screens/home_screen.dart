import 'dart:async';

import 'package:flutter/material.dart';

import '../api/models.dart';
import '../state/session.dart';
import '../ui/common.dart';
import '../ui/theme.dart';
import 'account/reviews_screen.dart';
import 'campaigns/campaigns_screen.dart';
import 'counter/counter_screen.dart';
import 'counter/counter_settings.dart';
import 'site_menu.dart';

/// Ana sayfa (giriş sonrası ilk ekran): web sitesinin ana sayfası gibi slogan, "Mektup Yaz" / "Gönderi Takibi",
/// kullanıcının özlem sayacı (varsa logonun yerinde), kampanyalar, nasıl çalışır, özellikler ve yorumlar.
class HomeScreen extends StatefulWidget {
  const HomeScreen({super.key});

  @override
  State<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends State<HomeScreen> {
  late final CounterStore _counterStore;
  CounterSettings? _counter;
  Timer? _timer;
  Future<List<CampaignCard>>? _campaigns;
  Future<ReviewPage>? _reviews;

  static const _features = [
    ('🎨', 'Kişiselleştir', 'Kağıt ve zarf rengi, yazı stili, mürekkep rengi, koku ve kartpostal seçin; fotoğraf ekleyin.'),
    ('⏱️', 'Sıra Beklemeden', 'Mektubunuzu evden yazın, biz basıp zarflayalım ve postaya verelim.'),
    ('📦', 'Takip Edilebilir', 'Mektubunuz yola çıktığında kayıtlı gönderi takip kodunuz SMS ile gelir.'),
    ('😊', 'Emoji Desteği', 'Emojiler renkli olarak basılır; mektubunuz sizin gibi konuşur.'),
    ('🖨️', 'Kaliteli Baskı', 'Kaliteli kağıt ve profesyonel yazıcılarla okunaklı, temiz bir sonuç.'),
    ('💾', 'Taslak ve Arşiv', 'Yarım kalan mektubu kaydedin, gönderdiklerinizi istediğiniz zaman tekrar okuyun.'),
  ];

  static const _steps = [
    ('Üye ol', 'Birkaç saniyede ücretsiz hesap aç.'),
    ('Yaz ve süsle', 'Mektubunu yaz, renkleri ve ekstraları seç.'),
    ('Öde', 'Fiyat dökümünü gör, kart veya mobil ödeme ile tamamla.'),
    ('Takip et', 'Basılıp postaya verilir, takip kodun SMS ile gelir.'),
  ];

  @override
  void initState() {
    super.initState();
    final session = AppScope.read(context);
    _counterStore = CounterStore(session.api.client, session.me?.email ?? '');
    _load();
    // Sayaç menüden (Özlem Sayacı) oluşturulur / değiştirilir / silinirse ana sayfa da güncellenir.
    CounterStore.changes.addListener(_onCounterChanged);
    _timer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (mounted && _counter != null) setState(() {});
    });
  }

  @override
  void dispose() {
    CounterStore.changes.removeListener(_onCounterChanged);
    _timer?.cancel();
    super.dispose();
  }

  void _load() {
    final api = AppScope.read(context).api;
    _campaigns = api.campaigns();
    _reviews = api.reviews();
    _loadCounter();
  }

  Future<void> _onCounterChanged() async {
    final cached = await _counterStore.loadCached();
    if (mounted) setState(() => _counter = cached);
  }

  /// Önce telefondaki kopya (anında), sonra hesaptaki güncel hâli (web sitesinde değişmiş olabilir).
  Future<void> _loadCounter() async {
    final cached = await _counterStore.loadCached();
    if (mounted) setState(() => _counter = cached);
    try {
      final fresh = await _counterStore.fetch();
      if (mounted) setState(() => _counter = fresh);
    } catch (_) {
      // İnternet yoksa telefondaki kopya (veya logo) gösterilmeye devam eder.
    }
  }

  Future<void> _refresh() async {
    setState(_load);
    await Future.wait([
      _campaigns!.then((_) {}, onError: (_) {}),
      _reviews!.then((_) {}, onError: (_) {}),
    ]);
  }

  Future<void> _openCounter() =>
      Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => const CounterScreen()));

  @override
  Widget build(BuildContext context) {
    final session = AppScope.of(context);
    final shell = ShellScope.maybeOf(context);
    final prices = session.settings?.prices;
    return Scaffold(
      appBar: SiteAppBar.brand(actions: const [SiteMenuButton()]),
      body: RefreshIndicator(
        onRefresh: _refresh,
        child: ListView(padding: EdgeInsets.zero, children: [
          _hero(shell, prices),
          _campaignStrip(),
          _section('Nasıl çalışır?', _howItWorks()),
          _featuresBand(),
          _reviewsSection(),
          const SizedBox(height: 24),
        ]),
      ),
    );
  }

  // ---------------- Üst bölüm ----------------

  Widget _hero(ShellScope? shell, Prices? prices) {
    final counter = _counter;
    final sameDayNote = AppScope.of(context).settings?.sameDayNote ?? AppSettings.defaultSameDayNote;
    return Container(
      decoration: BoxDecoration(
        gradient: LinearGradient(
          begin: Alignment.topLeft,
          end: Alignment.bottomRight,
          colors: [Brand.paper, Brand.tint(const Color(0xFFF1E9E4), const Color(0xFF1E1A22))],
        ),
      ),
      padding: const EdgeInsets.fromLTRB(20, 24, 20, 28),
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        // Sitedeki gibi küçük ekranda görsel (veya sayaç) üstte.
        if (counter != null)
          _counterCard(counter)
        else
          Center(child: Image.asset('assets/images/logo.png', height: 190, semanticLabel: 'BiMektubum')),
        const SizedBox(height: 24),
        Text.rich(
          TextSpan(children: [
            const TextSpan(text: 'BiMektubum var,\n'),
            TextSpan(text: 'sana.', style: TextStyle(color: Brand.burgundy, fontStyle: FontStyle.italic)),
          ]),
          style: Brand.serif(size: 34, weight: FontWeight.w700, color: Brand.navy, height: 1.15),
        ),
        const SizedBox(height: 10),
        Text('Mektubunu yaz, gerisini bize bırak.', style: Brand.serif(size: 19, weight: FontWeight.w500, color: Brand.navy)),
        const SizedBox(height: 12),
        Text(
          'Sevdiklerine, askerdeki yakınına ya da cezaevindeki bir dostuna mektup göndermek için '
          'kağıda, kaleme, postane kuyruğuna gerek yok.',
          style: TextStyle(color: Brand.muted, fontSize: 15.5, height: 1.5),
        ),
        const SizedBox(height: 20),
        Row(children: [
          Expanded(
            child: FilledButton(
              style: FilledButton.styleFrom(minimumSize: const Size(0, 50)),
              onPressed: shell?.writeLetter,
              child: const Text('Mektup Yaz', style: TextStyle(fontSize: 16, fontWeight: FontWeight.w700)),
            ),
          ),
          const SizedBox(width: 10),
          Expanded(
            child: OutlinedButton(
              style: OutlinedButton.styleFrom(minimumSize: const Size(0, 50)),
              onPressed: () => shell?.select(ShellPage.tracking),
              child: const Text('Gönderi Takibi', style: TextStyle(fontSize: 16)),
            ),
          ),
        ]),
        // Aynı gün postaya teslim bilgisi (sitedeki yeşil not; metin Yönetim → SEO'dan, boşsa gizli).
        if (sameDayNote.isNotEmpty) ...[
          const SizedBox(height: 14),
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
            decoration: BoxDecoration(
              color: Brand.success.withValues(alpha: Brand.dark ? 0.18 : 0.10),
              borderRadius: BorderRadius.circular(10),
            ),
            child: Text(
              sameDayNote,
              style: TextStyle(color: Brand.success, fontWeight: FontWeight.w600, fontSize: 13.5),
            ),
          ),
        ],
        if (prices != null) ...[
          const SizedBox(height: 8),
          Text("Üyelik ücretsiz. Fiyatlar ${money(prices.basePrice)}${prices.vat}'den başlar.",
              style: TextStyle(color: Brand.muted, fontSize: 12.5)),
        ],
      ]),
    );
  }

  /// Kullanıcının özlem sayacı (sitede logonun yerinde gösterilen kart); dokununca sayaç ekranı açılır.
  Widget _counterCard(CounterSettings s) {
    final image = s.imagePath;
    return Semantics(
      button: true,
      label: 'Özlem sayacım',
      child: GestureDetector(
        onTap: _openCounter,
        child: CounterCardBox(
          imagePath: image,
          minHeight: 230,
          child: Container(
          clipBehavior: Clip.antiAlias,
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(20),
            gradient: const LinearGradient(
                begin: Alignment.topLeft, end: Alignment.bottomRight, colors: [Brand.navyBase, Brand.burgundyBase]),
            boxShadow: const [BoxShadow(color: Color(0x4026304E), blurRadius: 24, offset: Offset(0, 10))],
          ),
          child: Stack(alignment: Alignment.center, children: [
            if (image != null) ...[
              // Resmin tamamı görünür (kırpılmaz); kart yüksekliği resmin oranına göre ayarlanır.
              Positioned.fill(child: CounterPhoto(path: image)),
              const Positioned.fill(
                child: DecoratedBox(
                  decoration: BoxDecoration(
                    gradient: LinearGradient(
                      begin: Alignment.topCenter,
                      end: Alignment.bottomCenter,
                      colors: [Color(0x66000000), Color(0x59000000), Color(0x80000000)],
                    ),
                  ),
                ),
              ),
            ],
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 8),
              child: CounterFace(settings: s, now: DateTime.now(), scale: 0.72),
            ),
          ]),
          ),
        ),
      ),
    );
  }

  // ---------------- Kampanyalar ----------------

  Widget _campaignStrip() {
    return FutureBuilder<List<CampaignCard>>(
      future: _campaigns,
      builder: (context, snap) {
        final items = (snap.data ?? const <CampaignCard>[]).where((c) => c.isActive).take(3).toList();
        if (items.isEmpty) return const SizedBox.shrink();
        return Container(
          color: Brand.tint(const Color(0xFFFBEFF1), const Color(0xFF2A1C22)),
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [
              Text('🎉 Kampanya', style: TextStyle(color: Brand.burgundy, fontWeight: FontWeight.w700)),
              const Spacer(),
              TextButton(
                onPressed: () => ShellScope.maybeOf(context)?.select(ShellPage.campaigns),
                child: const Text('Tüm kampanyalar →'),
              ),
            ]),
            for (final c in items)
              Padding(
                padding: const EdgeInsets.only(top: 6),
                child: Material(
                  color: Brand.card,
                  borderRadius: BorderRadius.circular(10),
                  child: InkWell(
                    borderRadius: BorderRadius.circular(10),
                    onTap: () => Navigator.of(context).push(
                        MaterialPageRoute<void>(builder: (_) => CampaignDetailScreen(slug: c.slug, title: c.title))),
                    child: Padding(
                      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                      child: Row(children: [
                        Expanded(
                          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                            Text(c.title, style: TextStyle(fontWeight: FontWeight.w700, color: Brand.ink)),
                            const SizedBox(height: 2),
                            Text(c.statusText, style: TextStyle(color: Brand.muted, fontSize: 12)),
                          ]),
                        ),
                        if (c.badgeText != null)
                          Container(
                            padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                            decoration: BoxDecoration(color: Brand.burgundy, borderRadius: BorderRadius.circular(20)),
                            child: Text(c.badgeText!,
                                style: const TextStyle(color: Colors.white, fontSize: 12, fontWeight: FontWeight.w700)),
                          ),
                      ]),
                    ),
                  ),
                ),
              ),
          ]),
        );
      },
    );
  }

  // ---------------- Bölümler ----------------

  Widget _section(String title, Widget child, {Widget? trailing}) => Padding(
        padding: const EdgeInsets.fromLTRB(20, 28, 20, 4),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Row(children: [
            Expanded(child: Text(title, style: Brand.serif(size: 24, weight: FontWeight.w700, color: Brand.navy))),
            ?trailing,
          ]),
          const SizedBox(height: 16),
          child,
        ]),
      );

  Widget _howItWorks() => Column(children: [
        for (var i = 0; i < _steps.length; i++)
          Padding(
            padding: const EdgeInsets.only(bottom: 14),
            child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Container(
                width: 38,
                height: 38,
                alignment: Alignment.center,
                decoration: const BoxDecoration(shape: BoxShape.circle, gradient: Brand.gradient),
                child: Text('${i + 1}', style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: 16)),
              ),
              const SizedBox(width: 14),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(_steps[i].$1, style: TextStyle(fontWeight: FontWeight.w700, color: Brand.ink, fontSize: 15)),
                  const SizedBox(height: 2),
                  Text(_steps[i].$2, style: TextStyle(color: Brand.muted, fontSize: 13.5)),
                ]),
              ),
            ]),
          ),
      ]);

  Widget _featuresBand() {
    return Container(
      margin: const EdgeInsets.only(top: 16),
      color: Brand.paper2,
      padding: const EdgeInsets.fromLTRB(20, 28, 20, 24),
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        // Örnek mektup kağıdı (sitedeki "Mektubunuz böyle görünür").
        Container(
          padding: const EdgeInsets.fromLTRB(20, 18, 20, 16),
          decoration: BoxDecoration(
            color: const Color(0xFFFBF3DF),
            borderRadius: BorderRadius.circular(4),
            boxShadow: const [BoxShadow(color: Color(0x22000000), blurRadius: 14, offset: Offset(0, 6))],
          ),
          child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Text(
              'Sevgili Anneciğim,\n\nBurada her şey yolunda, merak etme. 🌿\nSeni çok özledim, mektubunu dört gözle bekliyorum. 💌',
              style: TextStyle(
                  fontFamily: 'cursive',
                  fontFamilyFallback: const ['Snell Roundhand', 'Segoe Script'],
                  fontSize: 21,
                  height: 1.35,
                  color: Brand.navyBase),
            ),
            const SizedBox(height: 10),
            const Align(
              alignment: Alignment.centerRight,
              child: Text('— Oğlun',
                  style: TextStyle(
                      fontFamily: 'cursive',
                      fontFamilyFallback: ['Snell Roundhand', 'Segoe Script'],
                      fontSize: 21,
                      color: Brand.navyBase)),
            ),
          ]),
        ),
        const SizedBox(height: 22),
        Text('Mektubunuz böyle görünür', style: Brand.serif(size: 22, weight: FontWeight.w700, color: Brand.navy)),
        const SizedBox(height: 8),
        Text('Klavyeden yazarsınız, alıcının eline kağıt kokan gerçek bir mektup ulaşır.',
            style: TextStyle(color: Brand.ink, fontSize: 15)),
        const SizedBox(height: 6),
        for (final t in const [
          'El yazısı, klasik ya da modern yazı stili',
          'Krem, pembe, mavi kağıt; kraft veya renkli zarf',
          'Fotoğraf, kartpostal ve çiçek kokusu ekleme',
        ])
          Padding(
            padding: const EdgeInsets.only(top: 4),
            child: Text('•  $t', style: TextStyle(color: Brand.muted, fontSize: 14)),
          ),
        const SizedBox(height: 22),
        for (final f in _features)
          Container(
            margin: const EdgeInsets.only(bottom: 10),
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              color: Brand.card,
              borderRadius: BorderRadius.circular(14),
              border: Border.all(color: Brand.line),
            ),
            child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
              Text(f.$1, style: const TextStyle(fontSize: 26)),
              const SizedBox(width: 12),
              Expanded(
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(f.$2, style: TextStyle(fontWeight: FontWeight.w700, color: Brand.ink)),
                  const SizedBox(height: 2),
                  Text(f.$3, style: TextStyle(color: Brand.muted, fontSize: 13)),
                ]),
              ),
            ]),
          ),
      ]),
    );
  }

  Widget _reviewsSection() {
    return FutureBuilder<ReviewPage>(
      future: _reviews,
      builder: (context, snap) {
        final page = snap.data;
        if (page == null || page.items.isEmpty) return const SizedBox.shrink();
        return _section(
          'Müşterilerimiz ne diyor?',
          Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            Row(children: [
              Stars(rating: page.average),
              const SizedBox(width: 6),
              Text('${page.average.toStringAsFixed(1)} / 5 · ${page.count} değerlendirme',
                  style: TextStyle(color: Brand.muted, fontSize: 13)),
            ]),
            const SizedBox(height: 12),
            for (final r in page.items.take(3))
              Container(
                margin: const EdgeInsets.only(bottom: 10),
                padding: const EdgeInsets.all(14),
                decoration: BoxDecoration(
                  color: Brand.card,
                  borderRadius: BorderRadius.circular(14),
                  border: Border.all(color: Brand.line),
                ),
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Stars(rating: r.rating.toDouble(), size: 16),
                  const SizedBox(height: 6),
                  Text(r.comment, maxLines: 5, overflow: TextOverflow.ellipsis, style: TextStyle(color: Brand.ink)),
                  const SizedBox(height: 6),
                  Text(
                    [r.authorName, if (r.recipientCity != null) '${r.recipientCity} alıcısına'].join(' · '),
                    style: TextStyle(color: Brand.muted, fontSize: 12),
                  ),
                ]),
              ),
            Align(
              alignment: Alignment.centerRight,
              child: TextButton(
                onPressed: () =>
                    Navigator.of(context).push(MaterialPageRoute<void>(builder: (_) => const ReviewsScreen())),
                child: const Text('Tüm yorumlar →'),
              ),
            ),
          ]),
        );
      },
    );
  }
}
