import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../state/session.dart';
import '../ui/common.dart';
import '../ui/theme.dart';
import 'account/points_screen.dart';
import 'account/reviews_screen.dart';
import 'auth/register_screen.dart';
import 'counter/counter_screen.dart';

/// Ana ekrandaki sayfalar (HomeShell).
enum ShellPage { home, letters, campaigns, tracking, account }

/// Menünün ana ekrandaki sayfayı değiştirebilmesi için. Giriş ekranında yoktur.
class ShellScope extends InheritedWidget {
  const ShellScope({super.key, required this.page, required this.select, required this.writeLetter, required super.child});
  final ShellPage page;
  final ValueChanged<ShellPage> select;
  final VoidCallback writeLetter;

  static ShellScope? maybeOf(BuildContext context) => context.dependOnInheritedWidgetOfExactType<ShellScope>();

  @override
  bool updateShouldNotify(ShellScope old) => old.page != page;
}

/// Web sitesindeki ☰ menü butonu (navbar-toggler). Dokununca üst çubuğun altında menü açılır.
class SiteMenuButton extends StatelessWidget {
  const SiteMenuButton({super.key});

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(right: 12),
      child: Material(
        color: Colors.transparent,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(6),
          side: BorderSide(color: Brand.navy.withValues(alpha: 0.18)),
        ),
        child: InkWell(
          borderRadius: BorderRadius.circular(6),
          onTap: () => _open(context),
          child: Tooltip(
            message: 'Menüyü aç',
            child: SizedBox(width: 48, height: 40, child: Icon(Icons.menu, color: Brand.navy.withValues(alpha: 0.75), size: 26)),
          ),
        ),
      ),
    );
  }

  Future<void> _open(BuildContext context) async {
    // Menü üst çubuğun hemen altından açılır; çubuk ve şerit görünür kalır.
    final top = Scaffold.of(context).appBarMaxHeight ?? MediaQuery.of(context).padding.top + 63;
    final action = await showGeneralDialog<_MenuAction>(
      context: context,
      barrierDismissible: true,
      barrierLabel: 'Menüyü kapat',
      barrierColor: Colors.black26,
      transitionDuration: const Duration(milliseconds: 180),
      pageBuilder: (c, _, _) => _MenuPanel(top: top, items: _items(context)),
      transitionBuilder: (c, animation, _, child) {
        final curved = CurvedAnimation(parent: animation, curve: Curves.easeOutCubic);
        return Padding(
          padding: EdgeInsets.only(top: top),
          child: ClipRect(
            child: SizeTransition(sizeFactor: curved, alignment: Alignment.topCenter, child: child),
          ),
        );
      },
    );
    if (action != null && context.mounted) await action.run(context);
  }

  /// Web'deki menü sırası: Mektup Yaz, Kampanyalar, Blog, Yorumlar, S.S.S., Hakkımızda, İletişim; ardından üye menüsü.
  List<_MenuEntry> _items(BuildContext context) {
    final session = AppScope.read(context);
    final shell = ShellScope.maybeOf(context);
    final me = session.me;
    final base = session.api.client.baseUrl;
    Uri web(String path) => Uri.parse('$base$path');
    _MenuAction page(ShellPage p) => _MenuAction((_) async => shell?.select(p));
    _MenuAction push(Widget Function() screen) =>
        _MenuAction((c) => Navigator.of(c).push(MaterialPageRoute<void>(builder: (_) => screen())));

    final whatsApp = session.settings?.support.whatsAppUri;
    final signedIn = shell != null && me != null;
    return [
      if (signedIn) _MenuEntry('Ana Sayfa', page(ShellPage.home), selected: shell.page == ShellPage.home),
      if (signedIn) _MenuEntry('Mektup Yaz', _MenuAction((_) async => shell.writeLetter())),
      if (signedIn) _MenuEntry('Kampanyalar', page(ShellPage.campaigns), selected: shell.page == ShellPage.campaigns),
      // Gönderi takibi giriş gerektirir (yalnızca üyenin kendi mektupları).
      if (signedIn) _MenuEntry('Gönderi Takibi', page(ShellPage.tracking), selected: shell.page == ShellPage.tracking),
      _MenuEntry('Blog', _MenuAction.web(web('/blog'))),
      _MenuEntry('Yorumlar', push(() => const ReviewsScreen())),
      _MenuEntry('S.S.S.', _MenuAction.web(web('/sss'))),
      _MenuEntry('Hakkımızda', _MenuAction.web(web('/hakkimizda'))),
      _MenuEntry('İletişim', _MenuAction.web(web('/iletisim'))),
      if (signedIn) ...[
        _MenuEntry('Mektuplarım', page(ShellPage.letters), selected: shell.page == ShellPage.letters),
        _MenuEntry.header('👤 ${me.firstName}'),
        _MenuEntry('👤 Hesabım', page(ShellPage.account), selected: shell.page == ShellPage.account, sub: true),
        _MenuEntry('🎁 Puanlarım', push(() => const PointsScreen()), sub: true),
        _MenuEntry('❤️ Özlem Sayacı', push(() => const CounterScreen()), sub: true),
        if (whatsApp != null) _MenuEntry('WhatsApp Yardım', _MenuAction.web(whatsApp), sub: true, icon: const WhatsAppIcon(size: 19),
              color: Brand.dark ? const Color(0xFF25D366) : const Color(0xFF128C4C)),
        _MenuEntry('Çıkış Yap', _MenuAction(_logout), sub: true, divider: true),
      ] else ...[
        _MenuEntry('Giriş Yap', null, selected: true),
        _MenuEntry('Kayıt Ol', push(() => const RegisterScreen()), button: true),
      ],
    ];
  }

  static Future<void> _logout(BuildContext context) async {
    if (await confirm(context, title: 'Çıkış yapılsın mı?', message: 'Tekrar giriş yapmanız gerekecek.', ok: 'Çıkış yap') &&
        context.mounted) {
      await AppScope.read(context).logout();
    }
  }
}

/// Menüden seçilince, menü kapandıktan sonra butonun bağlamında çalışan iş.
class _MenuAction {
  const _MenuAction(this.run);
  final Future<void> Function(BuildContext context) run;

  /// Web sitesindeki sayfayı tarayıcıda açar.
  factory _MenuAction.web(Uri uri) => _MenuAction((c) async {
        if (!await launchUrl(uri, mode: LaunchMode.externalApplication) && c.mounted) {
          showMessage(c, 'Bağlantı açılamadı.', error: true);
        }
      });
}

class _MenuEntry {
  _MenuEntry(this.label, this.action, {this.selected = false, this.sub = false, this.button = false, this.divider = false, this.icon, this.color})
      : header = false;
  _MenuEntry.header(this.label)
      : action = null,
        selected = false,
        sub = false,
        button = false,
        divider = false,
        icon = null,
        color = null,
        header = true;

  final String label;

  /// Etiketin solundaki simge (emojisi olmayan satırlar için).
  final Widget? icon;

  /// Yazı rengi; null: menünün olağan rengi.
  final Color? color;

  /// null: menüyü kapatmaktan başka bir şey yapmaz (bulunulan sayfa).
  final _MenuAction? action;
  final bool selected;

  /// Üye açılır menüsündeki öğe (web'deki dropdown-item).
  final bool sub;
  final bool button;
  final bool divider;
  final bool header;
}

/// Web'deki açılmış mobil menü: krem zeminde alt alta bağlantılar; üye bölümü beyaz kutuda.
class _MenuPanel extends StatelessWidget {
  const _MenuPanel({required this.top, required this.items});
  final double top;
  final List<_MenuEntry> items;

  @override
  Widget build(BuildContext context) {
    final main = items.where((e) => !e.sub && !e.header).toList();
    final header = items.where((e) => e.header).firstOrNull;
    final sub = items.where((e) => e.sub).toList();
    final maxHeight = MediaQuery.of(context).size.height - top - 24;

    Widget link(_MenuEntry e) {
      if (e.button) {
        return Padding(
          padding: const EdgeInsets.fromLTRB(16, 6, 16, 6),
          child: Align(
            alignment: Alignment.centerLeft,
            child: FilledButton(
              style: FilledButton.styleFrom(minimumSize: const Size(0, 36), padding: const EdgeInsets.symmetric(horizontal: 16)),
              onPressed: () => Navigator.of(context).pop(e.action),
              child: Text(e.label),
            ),
          ),
        );
      }
      return InkWell(
        onTap: () => Navigator.of(context).pop(e.action),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 11),
          child: Text(e.label,
              style: TextStyle(
                  fontSize: 16, fontWeight: FontWeight.w500, color: e.selected ? Brand.burgundy : Brand.navy)),
        ),
      );
    }

    Widget subItem(_MenuEntry e) => InkWell(
          onTap: () => Navigator.of(context).pop(e.action),
          child: Container(
            width: double.infinity,
            color: e.selected ? Brand.burgundy.withValues(alpha: Brand.dark ? 0.2 : 0.08) : null,
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 10),
            child: Row(children: [
              if (e.icon != null) ...[e.icon!, const SizedBox(width: 5)],
              Expanded(child: Text(e.label, style: TextStyle(fontSize: 15, color: e.selected ? Brand.burgundy : e.color ?? Brand.ink))),
            ]),
          ),
        );

    return Align(
      alignment: Alignment.topCenter,
      child: Material(
        color: Brand.paper,
        elevation: 6,
        shadowColor: Colors.black38,
        child: ConstrainedBox(
          constraints: BoxConstraints(maxHeight: maxHeight),
          child: SingleChildScrollView(
            padding: const EdgeInsets.symmetric(vertical: 6),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children: [
              for (final e in main) link(e),
              if (header != null) ...[
                Padding(
                  padding: const EdgeInsets.fromLTRB(16, 11, 16, 8),
                  child: Row(children: [
                    Text(header.label, style: TextStyle(fontSize: 16, fontWeight: FontWeight.w500, color: Brand.navy)),
                    Icon(Icons.arrow_drop_down, color: Brand.navy),
                  ]),
                ),
                // Web'deki üye açılır menüsü: çerçeveli beyaz kutu.
                Container(
                  margin: const EdgeInsets.fromLTRB(16, 0, 16, 10),
                  padding: const EdgeInsets.symmetric(vertical: 6),
                  decoration: BoxDecoration(
                    color: Brand.card,
                    borderRadius: BorderRadius.circular(6),
                    border: Border.all(color: Brand.line),
                  ),
                  child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
                    for (final e in sub) ...[
                      if (e.divider) const Divider(height: 12),
                      subItem(e),
                    ],
                  ]),
                ),
              ],
            ]),
          ),
        ),
      ),
    );
  }
}
