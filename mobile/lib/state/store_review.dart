import 'package:flutter/foundation.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:in_app_review/in_app_review.dart';

/// Mağaza puanlama penceresi (App Store / Google Play uygulama içi değerlendirme).
///
/// Mektubu teslim edilen müşteriye otomatik sorulur. Pencereyi gösterip göstermemeye
/// sonunda Apple / Google karar verir (Apple yılda en fazla 3 kez gösterir; puan verilmişse bir daha göstermez).
/// Biz de rahatsız etmemek için en fazla [_interval] süresinde bir ve oturum başına bir kez isteriz.
class StoreReview {
  StoreReview._();

  static const _key = 'store_review_requested_at';
  static const _interval = Duration(days: 120);
  static const _storage = FlutterSecureStorage();
  static bool _askedThisSession = false;

  /// Teslim edilmiş bir mektup varsa ve süre dolduysa puanlama penceresini ister.
  /// [delay]: ekran açılır açılmaz değil, kullanıcı sonucu gördükten sonra çıksın diye.
  static Future<void> askAfterDelivery({Duration delay = const Duration(seconds: 2)}) async {
    if (_askedThisSession || kIsWeb) return;
    _askedThisSession = true; // aynı oturumda liste + detay ekranı iki kez tetiklemesin
    try {
      final last = DateTime.tryParse(await _storage.read(key: _key) ?? '');
      if (last != null && DateTime.now().difference(last) < _interval) return;

      final review = InAppReview.instance;
      if (!await review.isAvailable()) return;
      await Future<void>.delayed(delay);
      await review.requestReview();
      await _storage.write(key: _key, value: DateTime.now().toIso8601String());
    } catch (_) {
      // Puanlama penceresi açılamazsa uygulama akışı etkilenmez.
    }
  }
}
