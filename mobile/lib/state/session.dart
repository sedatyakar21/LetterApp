import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart' show ThemeMode;
import 'package:flutter/widgets.dart';
import 'package:package_info_plus/package_info_plus.dart';

import '../api/api_client.dart';
import '../api/bimektup_api.dart';
import '../api/models.dart';

enum SessionStatus { loading, signedOut, signedIn, offline }

/// Uygulamanın ortak durumu: oturum, sunucu ayarları (fiyat, seçenekler) ve üye bilgileri.
class Session extends ChangeNotifier {
  Session({ApiClient? client}) : api = BiMektupApi(client ?? ApiClient()) {
    api.client.onSessionExpired = () {
      me = null;
      _set(SessionStatus.signedOut, message: 'Oturumunuz sona erdi. Lütfen tekrar giriş yapın.');
    };
  }

  final BiMektupApi api;

  SessionStatus status = SessionStatus.loading;
  AppSettings? settings;
  Locations locations = Locations.empty;
  Me? me;
  String? message;

  /// Yüklü uygulamanın sürümü ("1.1.2") ve paket adı; açılışta okunur.
  String? appVersion;
  String? packageName;

  bool get _isIos => defaultTargetPlatform == TargetPlatform.iOS;

  /// Sunucudaki güncelleme ayarına göre bu kurulumun güncellenmesi gerekiyor mu.
  UpdateNeed get updateNeed {
    final info = settings?.appUpdate, version = appVersion;
    if (info == null || version == null) return UpdateNeed.none;
    return info.need(version, isIos: _isIos);
  }

  /// Güncelleme uyarısındaki "Güncelle" düğmesinin açtığı mağaza sayfası (iPhone'da girilmemişse null).
  String? get storeUrl {
    final url = settings?.appUpdate?.platform(isIos: _isIos).storeUrl;
    if (url != null && url.isNotEmpty) return url;
    if (!_isIos && packageName != null) return 'https://play.google.com/store/apps/details?id=$packageName';
    return null;
  }

  /// Mektup listesi gibi ekranların yenilenmesi için sayaç (ödeme / kayıt sonrası artar).
  int lettersVersion = 0;

  /// Görünüm: telefonun ayarı (varsayılan), her zaman açık veya her zaman koyu. Cihazda saklanır.
  ThemeMode themeMode = ThemeMode.system;
  bool _themeLoaded = false;

  Future<void> setThemeMode(ThemeMode mode) async {
    themeMode = mode;
    notifyListeners();
    await api.client.writePreference('theme', mode.name);
  }

  Future<void> start() async {
    if (!_themeLoaded) {
      _themeLoaded = true;
      final saved = await api.client.readPreference('theme');
      themeMode = ThemeMode.values.firstWhere((m) => m.name == saved, orElse: () => ThemeMode.system);
    }
    _set(SessionStatus.loading);
    if (appVersion == null) {
      try {
        final info = await PackageInfo.fromPlatform();
        appVersion = info.version;
        packageName = info.packageName;
      } catch (_) {
        // Sürüm okunamazsa güncelleme uyarısı gösterilmez.
      }
    }
    try {
      final results = await Future.wait([api.config(), api.locations()]);
      settings = results[0] as AppSettings;
      locations = results[1] as Locations;
      await api.client.restoreSession();
      if (api.client.hasSession) {
        me = await api.me();
        _set(SessionStatus.signedIn);
      } else {
        _set(SessionStatus.signedOut);
      }
    } on ApiException catch (e) {
      if (e.isUnauthorized) {
        _set(SessionStatus.signedOut);
      } else {
        _set(SessionStatus.offline, message: e.message);
      }
    }
  }

  Future<void> login(String email, String password) async {
    await api.login(email, password);
    me = await api.me();
    _set(SessionStatus.signedIn);
  }

  Future<void> afterRegister() async {
    me = await api.me();
    _set(SessionStatus.signedIn);
  }

  Future<void> refreshMe() async {
    me = await api.me();
    notifyListeners();
  }

  void lettersChanged() {
    lettersVersion++;
    notifyListeners();
  }

  /// Çıkıştan önce, oturum anahtarı hâlâ geçerliyken çağrılır (ör. anlık bildirim cihaz kaydını silmek için).
  Future<void> Function()? beforeLogout;

  Future<void> logout() async {
    try {
      await beforeLogout?.call();
    } catch (_) {
      // Çıkış her durumda tamamlanır.
    }
    await api.client.clearTokens();
    me = null;
    _set(SessionStatus.signedOut);
  }

  void _set(SessionStatus s, {String? message}) {
    status = s;
    this.message = message;
    notifyListeners();
  }
}

/// Session'a ağaçtan erişim: `AppScope.of(context)` (dinleyerek) / `AppScope.read(context)`.
class AppScope extends InheritedNotifier<Session> {
  const AppScope({super.key, required Session session, required super.child}) : super(notifier: session);

  static Session of(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<AppScope>()!.notifier!;

  static Session read(BuildContext context) =>
      (context.getElementForInheritedWidgetOfExactType<AppScope>()!.widget as AppScope).notifier!;
}
