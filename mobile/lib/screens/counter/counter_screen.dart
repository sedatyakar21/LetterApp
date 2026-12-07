import 'dart:async';
import 'dart:io';
import 'dart:ui' show ImageFilter;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:intl/intl.dart';

import '../../api/api_client.dart';
import '../../state/session.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';
import 'counter_edit_screen.dart';
import 'counter_settings.dart';

/// Özlem sayacı: seçilen tarihten bu yana geçen (veya o tarihe kalan) gün / saat / dakika / saniye,
/// galeriden seçilen arka plan görselinin üzerinde. Sayaç üyenin hesabında saklanır (web sitesiyle ortak).
class CounterScreen extends StatefulWidget {
  const CounterScreen({super.key});

  @override
  State<CounterScreen> createState() => _CounterScreenState();
}

class _CounterScreenState extends State<CounterScreen> {
  late final CounterStore _store;
  CounterSettings? _settings;
  bool _loading = true;
  String? _error;
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    final session = AppScope.read(context);
    _store = CounterStore(session.api.client, session.me?.email ?? '');
    _load();
    // Saniye her saniye değişir; ekran görünmüyorken de çalışması zararsızdır (yalnızca yeniden çizim).
    _timer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (mounted && _settings != null) setState(() {});
    });
  }

  /// Önce telefondaki kopya (anında), sonra hesaptaki güncel hâli (web sitesinde değişmiş olabilir).
  Future<void> _load() async {
    final cached = await _store.loadCached();
    if (!mounted) return;
    setState(() {
      _settings = cached;
      _loading = cached == null;
      _error = null;
    });
    try {
      final fresh = await _store.fetch();
      if (mounted) setState(() => _settings = fresh);
    } on ApiException catch (e) {
      // İnternet yoksa telefondaki kopya gösterilmeye devam eder.
      if (mounted && cached == null) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  Future<void> _edit() async {
    final result = await Navigator.of(context).push<CounterEditResult>(
      MaterialPageRoute(builder: (_) => CounterEditScreen(store: _store, initial: _settings)),
    );
    if (result == null || !mounted) return;
    if (result.deleted) {
      setState(() => _settings = null);
      showMessage(context, 'Sayaç silindi.');
    } else if (result.settings case final s?) {
      setState(() => _settings = s);
    }
  }

  @override
  Widget build(BuildContext context) {
    if (_loading) return const Scaffold(body: Center(child: CircularProgressIndicator()));
    final s = _settings;
    if (s == null) {
      if (_error case final error?) {
        return Scaffold(
          appBar: SiteAppBar(title: const Text('Özlem Sayacı')),
          body: Center(
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: Column(mainAxisSize: MainAxisSize.min, children: [
                Text(error, textAlign: TextAlign.center),
                const SizedBox(height: 12),
                FilledButton.tonal(onPressed: _load, child: const Text('Tekrar dene')),
              ]),
            ),
          ),
        );
      }
      return _EmptyCounter(onCreate: _edit);
    }

    return AnnotatedRegion<SystemUiOverlayStyle>(
      value: SystemUiOverlayStyle.light,
      child: Scaffold(
        body: Stack(fit: StackFit.expand, children: [
          _Background(imagePath: s.imagePath),
          SafeArea(
            child: Column(children: [
              Padding(
                padding: const EdgeInsets.all(8),
                child: Row(children: [
                  // Hesabım'dan açıldığında geri dönüş.
                  if (Navigator.of(context).canPop())
                    IconButton.filledTonal(
                      tooltip: 'Geri',
                      style: IconButton.styleFrom(backgroundColor: Colors.black26, foregroundColor: Colors.white),
                      onPressed: () => Navigator.of(context).pop(),
                      icon: const Icon(Icons.arrow_back),
                    ),
                  const Spacer(),
                  IconButton.filledTonal(
                    tooltip: 'Sayacı düzenle',
                    style: IconButton.styleFrom(backgroundColor: Colors.black26, foregroundColor: Colors.white),
                    onPressed: _edit,
                    icon: const Icon(Icons.tune),
                  ),
                ]),
              ),
              Expanded(child: Center(child: SingleChildScrollView(child: CounterFace(settings: s, now: DateTime.now())))),
              Padding(
                padding: const EdgeInsets.only(bottom: 16),
                child: Text(
                  s.mode == CounterMode.since
                      ? '${_whenText(s.date)} tarihinden beri'
                      : '${_whenText(s.date)} tarihine kadar',
                  style: const TextStyle(color: Colors.white70, fontSize: 13, shadows: _shadow),
                ),
              ),
            ]),
          ),
        ]),
      ),
    );
  }

  static String _whenText(DateTime d) => DateFormat('d MMMM yyyy, HH:mm', 'tr_TR').format(d);
}

/// Açık renkli fotoğraflarda da okunsun diye iki katmanlı gölge.
const _shadow = [
  Shadow(color: Colors.black54, blurRadius: 10, offset: Offset(0, 2)),
  Shadow(color: Colors.black38, blurRadius: 2, offset: Offset(0, 1)),
];

/// Sayaç yazı yüzü: el yazısı fontu (Android "cursive", iOS Snell Roundhand).
TextStyle _hand(double size, Color color) => TextStyle(
      fontFamily: 'cursive',
      fontFamilyFallback: const ['Snell Roundhand', 'Segoe Script'],
      fontSize: size,
      color: color,
      fontWeight: FontWeight.w700,
      height: 1.05,
      shadows: _shadow,
    );

/// Sayacın kendisi: üst yazı, gün-saat-dakika-saniye, alt yazı. Düzenleme ekranında önizleme olarak da kullanılır.
class CounterFace extends StatelessWidget {
  const CounterFace({super.key, required this.settings, required this.now, this.scale = 1});
  final CounterSettings settings;
  final DateTime now;
  final double scale;

  static const _units = [
    ('Gün', Color(0xFFE53935), 64.0),
    ('Saat', Color(0xFFFF8F00), 46.0),
    ('Dakika', Color(0xFFFFD54F), 34.0),
    ('Saniye', Color(0xFFC5E1A5), 26.0),
  ];

  @override
  Widget build(BuildContext context) {
    final s = settings;
    final p = CounterParts.at(s, now);
    final values = [p.days.toString(), _two(p.hours), _two(p.minutes), _two(p.seconds)];
    final k = scale;

    Widget line(String emoji, String text) => Wrap(
          alignment: WrapAlignment.center,
          crossAxisAlignment: WrapCrossAlignment.center,
          spacing: 12 * k,
          children: [
            if (emoji.isNotEmpty) Text(emoji, style: TextStyle(fontSize: 40 * k)),
            if (text.isNotEmpty) Text(text, textAlign: TextAlign.center, style: _hand(46 * k, Colors.white)),
          ],
        );

    return Padding(
      padding: EdgeInsets.symmetric(horizontal: 20 * k, vertical: 12 * k),
      child: Column(mainAxisSize: MainAxisSize.min, children: [
        line(s.topEmoji, s.topText),
        SizedBox(height: 18 * k),
        if (p.finished)
          Text('Gün geldi! 🎉', style: _hand(48 * k, const Color(0xFFFFD54F)))
        else
          FittedBox(
            fit: BoxFit.scaleDown,
            child: Row(crossAxisAlignment: CrossAxisAlignment.end, children: [
              for (var i = 0; i < _units.length; i++)
                Padding(
                  padding: EdgeInsets.symmetric(horizontal: 10 * k),
                  child: Column(mainAxisSize: MainAxisSize.min, children: [
                    Text(values[i], style: _hand(_units[i].$3 * k, _units[i].$2)),
                    SizedBox(height: 4 * k),
                    Text(_units[i].$1, style: _hand(22 * k, Colors.white)),
                  ]),
                ),
            ]),
          ),
        SizedBox(height: 22 * k),
        line(s.bottomEmoji, s.bottomText),
      ]),
    );
  }

  static String _two(int v) => v.toString().padLeft(2, '0');
}

/// Sayaç görseli: resmin tamamı görünür (kırpılmaz); alanın kalan kısmını aynı resmin bulanık hali doldurur.
class CounterPhoto extends StatelessWidget {
  const CounterPhoto({super.key, required this.path});
  final String path;

  @override
  Widget build(BuildContext context) {
    final image = FileImage(File(path));
    Widget fallback(BuildContext _, Object _, StackTrace? _) => const ColoredBox(color: Brand.navyBase);
    return Stack(fit: StackFit.expand, children: [
      ClipRect(
        child: ImageFiltered(
          imageFilter: ImageFilter.blur(sigmaX: 18, sigmaY: 18, tileMode: TileMode.mirror),
          child: Image(image: image, fit: BoxFit.cover, errorBuilder: fallback),
        ),
      ),
      Image(image: image, fit: BoxFit.contain, errorBuilder: (_, _, _) => const SizedBox()),
    ]);
  }

  static final _sizes = <String, Future<Size?>>{};
  static final _known = <String, Size>{};

  /// Daha önce okunmuş boyut (kart ilk karede doğru yükseklikte çizilsin, sonradan uzayıp kaymasın).
  static Size? knownSize(String path) => _known[path];

  /// Resmin piksel boyutu (kart yüksekliğini resmin oranına göre ayarlamak için); okunamazsa null.
  static Future<Size?> sizeOf(String path) => _sizes.putIfAbsent(path, () {
        final done = Completer<Size?>();
        final stream = FileImage(File(path)).resolve(ImageConfiguration.empty);
        late final ImageStreamListener listener;
        listener = ImageStreamListener((info, _) {
          final size = Size(info.image.width.toDouble(), info.image.height.toDouble());
          _known[path] = size;
          if (!done.isCompleted) done.complete(size);
          stream.removeListener(listener);
        }, onError: (_, _) {
          if (!done.isCompleted) done.complete(null);
          stream.removeListener(listener);
        });
        stream.addListener(listener);
        return done.future;
      });
}

/// Sayaç kartının yüksekliği: resim varsa resmin oranına göre (en az [minHeight], en fazla genişliğin 1,25 katı),
/// böylece resim kırpılmadan kartı doldurur. Yazılar daha fazla yer isterse kart uzar.
class CounterCardBox extends StatelessWidget {
  const CounterCardBox({super.key, required this.imagePath, required this.minHeight, required this.child});
  final String? imagePath;
  final double minHeight;
  final Widget child;

  static const maxAspect = 1.25;

  @override
  Widget build(BuildContext context) {
    final path = imagePath;
    if (path == null) return ConstrainedBox(constraints: BoxConstraints(minHeight: minHeight), child: child);
    return LayoutBuilder(
      builder: (context, box) => FutureBuilder<Size?>(
        future: CounterPhoto.sizeOf(path),
        initialData: CounterPhoto.knownSize(path),
        builder: (context, snap) {
          var height = minHeight;
          final size = snap.data;
          if (size != null && size.width > 0 && box.maxWidth.isFinite) {
            height = (box.maxWidth * size.height / size.width).clamp(minHeight, box.maxWidth * maxAspect);
          }
          return ConstrainedBox(constraints: BoxConstraints(minHeight: height), child: child);
        },
      ),
    );
  }
}

/// Arka plan: seçilen görsel (yazılar okunsun diye hafif karartılır) veya marka renkleri.
class _Background extends StatelessWidget {
  const _Background({required this.imagePath});
  final String? imagePath;

  @override
  Widget build(BuildContext context) {
    final path = imagePath;
    if (path == null) {
      return const DecoratedBox(
        decoration: BoxDecoration(
          gradient: LinearGradient(
            begin: Alignment.topLeft,
            end: Alignment.bottomRight,
            colors: [Brand.navyBase, Brand.burgundyBase],
          ),
        ),
      );
    }
    return Stack(fit: StackFit.expand, children: [
      CounterPhoto(path: path),
      const DecoratedBox(
        decoration: BoxDecoration(
          gradient: LinearGradient(
            begin: Alignment.topCenter,
            end: Alignment.bottomCenter,
            colors: [Color(0x66000000), Color(0x59000000), Color(0x80000000)],
          ),
        ),
      ),
    ]);
  }
}

class _EmptyCounter extends StatelessWidget {
  const _EmptyCounter({required this.onCreate});
  final VoidCallback onCreate;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: SiteAppBar(title: const Text('Özlem Sayacı')),
      body: ListView(padding: const EdgeInsets.all(24), children: [
        const SizedBox(height: 40),
        const Text('❤️', textAlign: TextAlign.center, style: TextStyle(fontSize: 64)),
        const SizedBox(height: 16),
        Text('Ayrılık gününden bu yana geçen ya da kavuşmanıza kalan süreyi saniye saniye takip edin.',
            textAlign: TextAlign.center, style: TextStyle(color: Brand.ink, fontSize: 16)),
        const SizedBox(height: 8),
        Text('Arka plana galerinizden dilediğiniz fotoğrafı koyabilirsiniz. Sayaç hesabınıza kaydedilir; '
            'bimektubum.com/sayac adresinde de aynı sayacı görürsünüz.',
            textAlign: TextAlign.center, style: TextStyle(color: Brand.muted, fontSize: 13)),
        const SizedBox(height: 28),
        FilledButton.icon(onPressed: onCreate, icon: const Icon(Icons.add), label: const Text('Sayaç oluştur')),
      ]),
    );
  }
}
