import 'dart:async';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

import '../screens/account/points_screen.dart';
import '../screens/letters/letter_detail_screen.dart';
import '../screens/site_menu.dart' show ShellPage;
import '../screens/tracking_screen.dart';
import 'session.dart';

/// Anlık bildirimler (Firebase Cloud Messaging).
///
/// Üye giriş yapınca bildirim izni istenir ve cihaz kimliği sunucuya kaydedilir (api/mobile/devices); çıkışta silinir.
/// Bildirime dokunulunca sunucunun gönderdiği veriye göre ilgili ekran açılır:
/// `screen` = letter (letterId) / tracking (trackingCode) / points / home.
/// Uygulama açıkken gelen bildirim sistem tarafından gösterilmez; ekranın altında kısa bir mesaj çıkar.
///
/// Firebase yapılandırması yoksa (ör. iOS'ta GoogleService-Info.plist eklenmeden) sessizce devre dışı kalır.
class PushNotifications {
  PushNotifications(this.session, {required this.navigatorKey, required this.messengerKey});

  /// Ana ekranın sekmesini seçer (HomeShell açıkken kaydeder): "campaigns" / "letters" / "home" bildirimleri için.
  static ValueChanged<ShellPage>? selectShellPage;

  final Session session;
  final GlobalKey<NavigatorState> navigatorKey;
  final GlobalKey<ScaffoldMessengerState> messengerKey;

  bool _available = false;
  bool _syncing = false;
  String? _token;

  /// Cihazın hangi üye için kaydedildiği (aynı üye için tekrar kaydedilmez).
  String? _registeredFor;

  /// Giriş yapılmadan dokunulan bildirim: giriş yapılınca açılır.
  Map<String, dynamic>? _pending;

  Future<void> init() async {
    try {
      await Firebase.initializeApp();
    } catch (e) {
      debugPrint('Anlık bildirimler kapalı (Firebase yapılandırılmamış): $e');
      return;
    }
    _available = true;
    final messaging = FirebaseMessaging.instance;
    FirebaseMessaging.onMessage.listen(_onForeground);
    FirebaseMessaging.onMessageOpenedApp.listen((m) => _open(m.data));
    // Klasik FCM kayıt kimliği kullanılır (sunucu FCM v1 "message.token" ile gönderir). Yeni register()/onRegistered
    // Firebase Kurulum Kimliği (FID) verir; sunucu FID ile gönderime geçmeden bunlara geçilmez.
    // ignore: deprecated_member_use
    messaging.onTokenRefresh.listen((t) {
      _token = t;
      _registeredFor = null;
      _sync();
    });
    session.beforeLogout = _unregister;
    session.addListener(_sync);
    // Uygulama kapalıyken bildirime dokunularak açıldıysa.
    final initial = await messaging.getInitialMessage();
    if (initial != null) _open(initial.data);
    _sync();
  }

  /// Oturum değişince: giriş yapılmışsa cihazı kaydeder ve bekleyen bildirimi açar.
  Future<void> _sync() async {
    if (!_available || _syncing || session.status != SessionStatus.signedIn) return;
    final me = session.me;
    if (me == null) return;
    _syncing = true;
    try {
      if (_registeredFor != me.email) {
        final settings = await FirebaseMessaging.instance.requestPermission();
        if (settings.authorizationStatus == AuthorizationStatus.denied) {
          _registeredFor = me.email; // izin verilmedi: bu oturumda tekrar sorulmaz
        } else {
          await _waitForApns();
          // ignore: deprecated_member_use
          _token ??= await FirebaseMessaging.instance.getToken();
          final token = _token;
          if (token != null) {
            await session.api.client.post('/api/mobile/devices', {
              'token': token,
              'platform': defaultTargetPlatform == TargetPlatform.iOS ? 'Ios' : 'Android',
            });
            _registeredFor = me.email;
          }
        }
      }
    } catch (e) {
      // Kayıt bir sonraki açılışta / oturum değişikliğinde yeniden denenir.
      debugPrint('Cihaz bildirim kaydı yapılamadı: $e');
    } finally {
      _syncing = false;
    }
    final pending = _pending;
    if (pending != null) {
      _pending = null;
      WidgetsBinding.instance.addPostFrameCallback((_) => _open(pending));
    }
  }

  /// iPhone'da Apple kimliği (APNs) izin verildikten birkaç saniye sonra gelir; o gelmeden FCM kimliği alınamaz.
  /// En fazla 10 sn beklenir; yine gelmezse kayıt sonraki açılışta yapılır.
  static Future<void> _waitForApns() async {
    if (defaultTargetPlatform != TargetPlatform.iOS) return;
    for (var i = 0; i < 20 && await FirebaseMessaging.instance.getAPNSToken() == null; i++) {
      await Future<void>.delayed(const Duration(milliseconds: 500));
    }
  }

  /// Çıkıştan önce (oturum anahtarı hâlâ geçerliyken): bu cihaz artık bu üyeye bildirim almaz.
  Future<void> _unregister() async {
    final token = _token;
    _registeredFor = null;
    if (!_available || token == null) return;
    try {
      await session.api.client.post('/api/mobile/devices/unregister', {'token': token}).timeout(const Duration(seconds: 5));
    } catch (e) {
      debugPrint('Cihaz bildirim kaydı silinemedi: $e');
    }
  }

  void _onForeground(RemoteMessage message) {
    final data = message.data;
    // Mektup listesi / puan gibi ekranlar yenilensin.
    if (data['letterId'] != null || data['screen'] == 'letter') session.lettersChanged();
    if (data['screen'] == 'points') unawaited(session.refreshMe().catchError((_) {}));

    final n = message.notification;
    if (n == null) return;
    final page = _shellPage(data);
    final canOpen = _route(data) != null || (page != null && page != ShellPage.home);
    messengerKey.currentState?.showSnackBar(SnackBar(
      content: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.start, children: [
        if (n.title != null) Text(n.title!, style: const TextStyle(fontWeight: FontWeight.w700)),
        if (n.body != null) Text(n.body!),
      ]),
      duration: const Duration(seconds: 6),
      behavior: SnackBarBehavior.floating,
      action: canOpen ? SnackBarAction(label: 'Göster', onPressed: () => _open(data)) : null,
    ));
  }

  void _open(Map<String, dynamic> data) {
    if (session.status != SessionStatus.signedIn || navigatorKey.currentState == null) {
      _pending = data;
      return;
    }
    final route = _route(data);
    if (route != null) {
      navigatorKey.currentState!.push(route);
      return;
    }
    // Ana ekran sekmeleri: açık sayfalar kapatılıp ilgili sekme seçilir.
    final page = _shellPage(data);
    final select = selectShellPage;
    if (page != null && select != null) {
      navigatorKey.currentState!.popUntil((r) => r.isFirst);
      select(page);
    }
  }

  static ShellPage? _shellPage(Map<String, dynamic> data) => switch (data['screen']) {
        'campaigns' => ShellPage.campaigns,
        'letters' => ShellPage.letters,
        'home' => ShellPage.home,
        _ => null,
      };

  /// Bildirim verisinden açılacak ekran (ana sayfa için null: uygulama zaten orada açılır).
  static Route<void>? _route(Map<String, dynamic> data) {
    final letterId = data['letterId'] as String?;
    final code = data['trackingCode'] as String?;
    return switch (data['screen']) {
      'letter' when letterId != null && letterId.isNotEmpty =>
        MaterialPageRoute(builder: (_) => LetterDetailScreen(letterId: letterId)),
      'tracking' => MaterialPageRoute(builder: (_) => TrackingScreen(standalone: true, initialCode: code)),
      'points' => MaterialPageRoute(builder: (_) => const PointsScreen()),
      _ => null,
    };
  }
}
