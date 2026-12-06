import 'dart:convert';
import 'dart:io';

import 'package:flutter/foundation.dart' show ValueNotifier;
import 'package:path_provider/path_provider.dart';

import '../../api/api_client.dart';

/// Sayaç türü: bir tarihten bu yana geçen süre ("Sensiz 1143 gün geçti") veya bir tarihe kalan süre
/// ("Kavuşmamıza 45 gün kaldı").
enum CounterMode { since, until }

/// Sayaç ayarları. Üyenin hesabında saklanır (web sitesindeki /sayac ile aynı sayaç); internet yokken de
/// görünsün diye son hâli ve fotoğrafı telefonda da tutulur.
class CounterSettings {
  const CounterSettings({
    required this.date,
    this.mode = CounterMode.since,
    this.topText = defaultSinceTop,
    this.bottomText = defaultSinceBottom,
    this.topEmoji = '❤️',
    this.bottomEmoji = '😔',
    this.imagePath,
    this.imageUrl,
  });

  static const defaultSinceTop = 'Sensiz';
  static const defaultSinceBottom = 'Geçti';
  static const defaultUntilTop = 'Kavuşmamıza';
  static const defaultUntilBottom = 'Kaldı';

  final DateTime date;
  final CounterMode mode;
  final String topText;
  final String bottomText;
  final String topEmoji;
  final String bottomEmoji;

  /// Telefondaki arka plan görseli (yoksa marka rengi kullanılır).
  final String? imagePath;

  /// Sunucudaki fotoğrafın adresi. Yeni seçilmiş, henüz yüklenmemiş fotoğrafta null.
  final String? imageUrl;

  CounterSettings copyWith({
    DateTime? date,
    CounterMode? mode,
    String? topText,
    String? bottomText,
    String? topEmoji,
    String? bottomEmoji,
    String? imagePath,
    String? imageUrl,
    bool clearImage = false,
  }) =>
      CounterSettings(
        date: date ?? this.date,
        mode: mode ?? this.mode,
        topText: topText ?? this.topText,
        bottomText: bottomText ?? this.bottomText,
        topEmoji: topEmoji ?? this.topEmoji,
        bottomEmoji: bottomEmoji ?? this.bottomEmoji,
        imagePath: clearImage ? null : (imagePath ?? this.imagePath),
        imageUrl: clearImage ? null : (imagePath != null ? imageUrl : (imageUrl ?? this.imageUrl)),
      );

  Map<String, Object?> toJson() => {
        'date': date.toUtc().toIso8601String(),
        'mode': mode.name,
        'top': topText,
        'bottom': bottomText,
        'topEmoji': topEmoji,
        'bottomEmoji': bottomEmoji,
        'image': imagePath,
        'imageUrl': imageUrl,
      };

  static CounterSettings? fromJson(Map<String, Object?> j) {
    final date = DateTime.tryParse(j['date'] as String? ?? '');
    if (date == null) return null;
    return CounterSettings(
      date: date.toLocal(),
      mode: j['mode'] == CounterMode.until.name ? CounterMode.until : CounterMode.since,
      topText: j['top'] as String? ?? defaultSinceTop,
      bottomText: j['bottom'] as String? ?? defaultSinceBottom,
      topEmoji: j['topEmoji'] as String? ?? '',
      bottomEmoji: j['bottomEmoji'] as String? ?? '',
      imagePath: j['image'] as String?,
      imageUrl: j['imageUrl'] as String?,
    );
  }

  /// Sunucunun döndürdüğü sayaç (/api/mobile/counter). Fotoğraf ayrıca indirilir ([imagePath] boş gelir).
  static CounterSettings fromApi(Map<String, dynamic> j) => CounterSettings(
        date: DateTime.parse(j['date'] as String).toLocal(),
        mode: (j['mode'] as String?)?.toLowerCase() == 'until' ? CounterMode.until : CounterMode.since,
        topText: j['topText'] as String? ?? '',
        bottomText: j['bottomText'] as String? ?? '',
        topEmoji: j['topEmoji'] as String? ?? '',
        bottomEmoji: j['bottomEmoji'] as String? ?? '',
        imageUrl: j['image'] as String?,
      );

  Map<String, Object?> toApi() => {
        'date': date.toUtc().toIso8601String(),
        'mode': mode == CounterMode.until ? 'Until' : 'Since',
        'topText': topText,
        'bottomText': bottomText,
        'topEmoji': topEmoji,
        'bottomEmoji': bottomEmoji,
      };
}

/// Sayaçta gösterilen süre parçaları.
class CounterParts {
  const CounterParts(this.days, this.hours, this.minutes, this.seconds, {this.finished = false});
  final int days, hours, minutes, seconds;

  /// "Kalan süre" sayacında tarih geldi / geçti.
  final bool finished;

  /// [now] anında sayaç değeri: geçen süre (tarih gelecekteyse 0) veya kalan süre (geçtiyse 0, [finished]).
  factory CounterParts.at(CounterSettings s, DateTime now) {
    var diff = s.mode == CounterMode.since ? now.difference(s.date) : s.date.difference(now);
    final finished = s.mode == CounterMode.until && diff <= Duration.zero;
    if (diff.isNegative) diff = Duration.zero;
    return CounterParts(diff.inDays, diff.inHours % 24, diff.inMinutes % 60, diff.inSeconds % 60, finished: finished);
  }
}

/// Sayacı üyenin hesabında saklar; son hâlini ve fotoğrafını telefonda önbellekte tutar.
/// [owner]: oturumdaki üye (başka biri giriş yaparsa önceki üyenin önbelleği kullanılmaz).
class CounterStore {
  CounterStore(this._client, this.owner);
  final ApiClient _client;
  final String owner;
  static const _key = 'counter';
  static const _api = '/api/mobile/counter';

  /// Sayaç kaydedilince / silinince artar; ana sayfa sayacı yeniden okur.
  static final changes = ValueNotifier<int>(0);

  /// Telefondaki son kopya (internet olmadan anında gösterilir).
  Future<CounterSettings?> loadCached() async {
    final raw = await _client.readPreference(_key);
    if (raw == null || raw.isEmpty) return null;
    try {
      final j = jsonDecode(raw) as Map<String, Object?>;
      if (j['owner'] != owner) return null;
      final s = CounterSettings.fromJson(j);
      // Görsel dosyası silinmişse (uygulama verisi temizlendi vb.) yeniden indirilene kadar marka rengi.
      // Adres kalır ki bir sonraki eşitlemede yeniden indirilsin.
      if (s?.imagePath case final path? when !File(path).existsSync()) {
        return s!.copyWith(clearImage: true).copyWith(imageUrl: s.imageUrl);
      }
      return s;
    } catch (_) {
      return null;
    }
  }

  /// Sunucudaki sayacı alır, fotoğrafı gerekiyorsa indirir ve önbelleği günceller. Sayaç yoksa null.
  Future<CounterSettings?> fetch() async {
    final json = await _client.get(_api);
    if (json == null) {
      await _cache(null);
      return null;
    }
    return _cache(await _withImage(CounterSettings.fromApi(json as Map<String, dynamic>)));
  }

  /// Sayacı hesaba kaydeder. Fotoğraf yeni seçildiyse yüklenir, kaldırıldıysa sunucudan da silinir.
  /// [previous]: kaydedilmiş önceki hâli (ilk kayıtta null).
  Future<CounterSettings> save(CounterSettings s, CounterSettings? previous) async {
    var json = await _client.put(_api, s.toApi()) as Map<String, dynamic>;
    final picked = s.imagePath != null && s.imageUrl == null;
    if (picked) {
      final path = s.imagePath!;
      json = await _client.upload('$_api/image', await File(path).readAsBytes(), _fileName(path), field: 'image')
          as Map<String, dynamic>;
    } else if (s.imagePath == null && s.imageUrl == null && previous?.imageUrl != null) {
      // Kullanıcı fotoğrafı kaldırdı (indirilemeyen fotoğrafta adres kalır; o durumda dokunulmaz).
      json = await _client.delete('$_api/image') as Map<String, dynamic>;
    }
    var saved = CounterSettings.fromApi(json);
    // Yüklenen fotoğraf zaten telefonda: yeniden indirmek yerine önbellek adına taşınır.
    if (picked && saved.imageUrl != null) {
      final target = await _imageFile(saved.imageUrl!);
      if (!await target.exists()) await File(s.imagePath!).copy(target.path);
      await deleteImage(s.imagePath);
      saved = saved.copyWith(imagePath: target.path, imageUrl: saved.imageUrl);
    } else if (saved.imageUrl != null) {
      saved = await _withImage(saved);
    }
    await _cache(saved);
    changes.value++;
    return saved;
  }

  Future<void> delete() async {
    await _client.delete(_api);
    await _cache(null);
    changes.value++;
  }

  /// Galeriden seçilen görseli uygulama klasörüne kopyalar; yeni dosyanın yolunu döner.
  Future<String> keepImage(String pickedPath) async {
    final dir = await getApplicationDocumentsDirectory();
    final ext = pickedPath.contains('.') ? pickedPath.substring(pickedPath.lastIndexOf('.')) : '.jpg';
    final target = '${dir.path}${Platform.pathSeparator}counter_pick_${DateTime.now().millisecondsSinceEpoch}$ext';
    await File(pickedPath).copy(target);
    return target;
  }

  Future<void> deleteImage(String? path) async {
    if (path == null) return;
    try {
      final f = File(path);
      if (await f.exists()) await f.delete();
    } catch (_) {
      // Silinemezse sorun değil; yalnızca yer kaplar.
    }
  }

  // ---------------- Yardımcılar ----------------

  /// Sunucudaki fotoğrafı önbellekte yoksa indirir.
  Future<CounterSettings> _withImage(CounterSettings s) async {
    final url = s.imageUrl;
    if (url == null) return s;
    final file = await _imageFile(url);
    if (!await file.exists()) {
      try {
        await file.writeAsBytes(await _client.getBytes(url), flush: true);
      } on ApiException {
        return s; // fotoğraf inemezse yazılar yine görünür; bir sonraki açılışta tekrar denenir
      }
    }
    return s.copyWith(imagePath: file.path, imageUrl: url);
  }

  /// Önbellekteki fotoğraf dosyası: adresteki sürüm (?v=...) değişince yeni dosya.
  Future<File> _imageFile(String url) async {
    final dir = await getApplicationDocumentsDirectory();
    final version = Uri.parse(url).queryParameters['v'] ?? url.hashCode.toUnsigned(32).toRadixString(16);
    return File('${dir.path}${Platform.pathSeparator}counter_bg_$version.img');
  }

  /// Önbelleği yazar ve artık kullanılmayan sayaç fotoğraflarını siler.
  Future<CounterSettings?> _cache(CounterSettings? s) async {
    await _client.writePreference(_key, s == null ? '' : jsonEncode({...s.toJson(), 'owner': owner}));
    try {
      final dir = await getApplicationDocumentsDirectory();
      await for (final f in dir.list()) {
        final name = f.uri.pathSegments.last;
        // Düzenleme ekranında seçilen (counter_pick_) dosyaları o ekran temizler.
        if (f is File && name.startsWith('counter_bg_') && f.path != s?.imagePath) await f.delete();
      }
    } catch (_) {
      // Temizlik başarısızsa sorun değil.
    }
    return s;
  }

  static String _fileName(String path) {
    final dot = path.lastIndexOf('.');
    return 'sayac${dot >= 0 ? path.substring(dot) : '.jpg'}';
  }
}
