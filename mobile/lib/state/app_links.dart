import 'package:flutter/material.dart';

import '../screens/letters/letter_detail_screen.dart';
import 'session.dart';

/// Site bağlantılarının uygulamada açılması (Android App Links / iOS Universal Links).
///
/// Bildirim, WhatsApp ya da e-postadaki `https://bimektubum.com/mektup/{no}` (ve altındaki `/yorum`) bağlantısına
/// dokunulduğunda uygulama kuruluysa bu ekran açılır: ilgili mektubun detayı (yorum bekliyorsa yorum kartı en üstte).
/// Giriş yapılmamışsa bağlantı saklanır, giriş yapılınca açılır. Diğer adresler uygulamaya hiç gelmez (yalnızca
/// /mektup/ yolu tanıtıldı); gelirse yok sayılır ve uygulama ana ekranda açılır.
class AppLinks with WidgetsBindingObserver {
  AppLinks(this.session, {required this.navigatorKey});

  final Session session;
  final GlobalKey<NavigatorState> navigatorKey;

  String? _pending;

  static final _guid = RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$');

  /// `runApp`'tan önce çağrılmalı: bağlantıyı uygulamanın varsayılan yönlendirmesinden önce bu sınıf yakalar.
  void init() {
    WidgetsBinding.instance.addObserver(this);
    // Uygulama kapalıyken bağlantıyla açıldıysa adres ilk rota olarak gelir.
    _pending = letterIdFrom(Uri.tryParse(WidgetsBinding.instance.platformDispatcher.defaultRouteName));
    session.addListener(_flush);
    _flush();
  }

  /// `/mektup/{guid}` ya da `/mektup/{guid}/yorum` → mektup no; diğer adresler için null.
  static String? letterIdFrom(Uri? uri) {
    final s = uri?.pathSegments.where((p) => p.isNotEmpty).toList() ?? const [];
    return s.length >= 2 && s[0] == 'mektup' && _guid.hasMatch(s[1]) ? s[1] : null;
  }

  @override
  Future<bool> didPushRouteInformation(RouteInformation routeInformation) async {
    final id = letterIdFrom(routeInformation.uri);
    if (id == null) return true; // tanınmayan adres: uygulama olduğu yerde kalır
    _pending = id;
    _flush();
    return true;
  }

  void _flush() {
    final id = _pending;
    if (id == null || session.status != SessionStatus.signedIn) return;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final nav = navigatorKey.currentState;
      if (nav == null || _pending != id) return;
      _pending = null;
      nav.push(MaterialPageRoute<void>(builder: (_) => LetterDetailScreen(letterId: id)));
    });
  }
}
