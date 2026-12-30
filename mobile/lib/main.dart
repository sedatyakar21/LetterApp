import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:intl/intl.dart';

import 'api/models.dart' show UpdateNeed;
import 'screens/app_update.dart';
import 'screens/auth/login_screen.dart';
import 'screens/home_shell.dart';
import 'state/app_links.dart';
import 'state/push.dart';
import 'state/session.dart';
import 'ui/common.dart';
import 'ui/keyboard_done_bar.dart';
import 'ui/theme.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  Intl.defaultLocale = 'tr_TR';
  await initializeDateFormatting('tr_TR');
  Brand.webFonts = true;
  final session = Session();
  final navigatorKey = GlobalKey<NavigatorState>();
  final messengerKey = GlobalKey<ScaffoldMessengerState>();
  // Site bağlantıları (bimektubum.com/mektup/...): runApp'tan önce kaydolur ki varsayılan yönlendirmeden önce yakalasın.
  AppLinks(session, navigatorKey: navigatorKey).init();
  runApp(BiMektupApp(session: session, navigatorKey: navigatorKey, messengerKey: messengerKey));
  session.start();
  // Anlık bildirimler: giriş yapılınca cihaz kaydı, bildirime dokununca ilgili ekran.
  unawaited(PushNotifications(session, navigatorKey: navigatorKey, messengerKey: messengerKey).init());
}

class BiMektupApp extends StatefulWidget {
  const BiMektupApp({super.key, required this.session, this.navigatorKey, this.messengerKey});
  final Session session;
  final GlobalKey<NavigatorState>? navigatorKey;
  final GlobalKey<ScaffoldMessengerState>? messengerKey;

  @override
  State<BiMektupApp> createState() => _BiMektupAppState();
}

/// Tema: kullanıcının seçimi (Sistem / Açık / Koyu) ve telefonun açık-koyu ayarı izlenir.
/// Renkler [Brand] üzerinden okunduğu için tema değişince tüm ekranlar yeniden çizilir.
class _BiMektupAppState extends State<BiMektupApp> with WidgetsBindingObserver {
  Brightness? _applied;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    widget.session.addListener(_onSession);
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    widget.session.removeListener(_onSession);
    super.dispose();
  }

  @override
  void didChangePlatformBrightness() => setState(() {});

  void _onSession() {
    if (_brightness != _applied) setState(() {});
  }

  Brightness get _brightness => switch (widget.session.themeMode) {
        ThemeMode.light => Brightness.light,
        ThemeMode.dark => Brightness.dark,
        ThemeMode.system => WidgetsBinding.instance.platformDispatcher.platformBrightness,
      };

  /// Sabit (const) olmayan tüm ekranların [Brand] renklerini yeniden okuması için.
  void _rebuildAll() {
    void mark(Element e) {
      e.markNeedsBuild();
      e.visitChildren(mark);
    }

    (context as Element).visitChildren(mark);
  }

  @override
  Widget build(BuildContext context) {
    final brightness = _brightness;
    final changed = _applied != null && _applied != brightness;
    _applied = brightness;
    final theme = buildTheme(brightness);
    if (changed) WidgetsBinding.instance.addPostFrameCallback((_) => _rebuildAll());
    final session = widget.session;
    return AppScope(
      session: session,
      child: MaterialApp(
        title: 'BiMektubum',
        navigatorKey: widget.navigatorKey,
        scaffoldMessengerKey: widget.messengerKey,
        debugShowCheckedModeBanner: false,
        theme: theme,
        themeAnimationDuration: Duration.zero,
        locale: const Locale('tr', 'TR'),
        supportedLocales: const [Locale('tr', 'TR')],
        localizationsDelegates: GlobalMaterialLocalizations.delegates,
        builder: (context, child) => KeyboardDoneBar(child: child ?? const SizedBox.shrink()),
        home: const RootGate(),
        // Bağlantıyla açılışta ilk rota site adresi olur (/mektup/...); uygulama her zaman ana ekrandan başlar,
        // mektubu AppLinks açar.
        onGenerateInitialRoutes: (_) => [
          MaterialPageRoute<void>(builder: (_) => const RootGate(), settings: const RouteSettings(name: '/')),
        ],
      ),
    );
  }
}

/// Oturum durumuna göre giriş ekranını veya ana ekranı gösterir.
class RootGate extends StatelessWidget {
  const RootGate({super.key});

  @override
  Widget build(BuildContext context) {
    final session = AppScope.of(context);
    // Yönetim → SEO'daki en düşük sürümden eski kurulum güncellenmeden kullanılamaz.
    if (session.status case SessionStatus.signedIn || SessionStatus.signedOut
        when session.updateNeed == UpdateNeed.required) {
      return const ForcedUpdateScreen();
    }
    return switch (session.status) {
      SessionStatus.loading => const _Splash(),
      SessionStatus.offline => Scaffold(
          body: SafeArea(child: ErrorView(message: session.message ?? 'Bağlantı kurulamadı.', onRetry: session.start)),
        ),
      // Güncel sürümden eskiyse açılışta bir kez "Güncelle / Sonra" uyarısı.
      SessionStatus.signedOut => const UpdatePrompt(child: LoginScreen()),
      SessionStatus.signedIn => const UpdatePrompt(child: HomeShell()),
    };
  }
}

class _Splash extends StatelessWidget {
  const _Splash();

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: Center(
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          const BrandWordmark(size: 30),
          const SizedBox(height: 32),
          const CircularProgressIndicator(),
        ]),
      ),
    );
  }
}
