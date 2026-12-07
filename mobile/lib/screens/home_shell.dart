import 'package:flutter/material.dart';

import '../state/push.dart';
import '../ui/theme.dart';
import 'account/account_screen.dart';
import 'campaigns/campaigns_screen.dart';
import 'home_screen.dart';
import 'letters/letters_screen.dart';
import 'site_menu.dart';
import 'tracking_screen.dart';

/// Ana ekran. Sayfalar üst çubuktaki ☰ menüsünden ([SiteMenuButton]) veya alttaki sekme çubuğundan seçilir.
class HomeShell extends StatefulWidget {
  const HomeShell({super.key});

  @override
  State<HomeShell> createState() => _HomeShellState();
}

class _HomeShellState extends State<HomeShell> {
  final _letters = GlobalKey<LettersScreenState>();
  // Giriş sonrası web sitesindeki gibi ana sayfa açılır.
  ShellPage _page = ShellPage.home;

  void _select(ShellPage page) {
    if (mounted) setState(() => _page = page);
  }

  @override
  void initState() {
    super.initState();
    // Bildirime dokunulunca ilgili sekme (Kampanyalar / Mektuplarım) açılabilsin.
    PushNotifications.selectShellPage = _select;
  }

  @override
  void dispose() {
    if (PushNotifications.selectShellPage == _select) PushNotifications.selectShellPage = null;
    super.dispose();
  }

  void _writeLetter() {
    _select(ShellPage.letters);
    _letters.currentState?.write();
  }

  @override
  Widget build(BuildContext context) {
    return ShellScope(
      page: _page,
      select: _select,
      writeLetter: _writeLetter,
      // Ana sayfa dışındaki bir sayfadayken geri tuşu önce ana sayfaya döner.
      child: PopScope(
        canPop: _page == ShellPage.home,
        onPopInvokedWithResult: (didPop, _) {
          if (!didPop) _select(ShellPage.home);
        },
        // Üstteki ☰ menü sayfalarda kalır; altta sık kullanılan sayfalar için ayrıca sekme çubuğu.
        child: Scaffold(
          body: IndexedStack(index: _page.index, children: [
            const HomeScreen(),
            LettersScreen(key: _letters),
            const CampaignsScreen(),
            const TrackingScreen(),
            const AccountScreen(),
          ]),
          bottomNavigationBar: _BottomBar(page: _page, onSelect: _select, onWrite: _writeLetter),
        ),
      ),
    );
  }
}

/// Alt menü: Ana Sayfa, Mektuplarım, Mektup Yaz, Kampanyalar, Hesabım. "Mektup Yaz" bir sayfa değil, yeni mektup
/// düzenleyicisini açan öne çıkarılmış düğmedir. Gönderi Takibi yalnızca ☰ menüde; o sayfadayken hiçbir sekme seçili görünmez.
class _BottomBar extends StatelessWidget {
  const _BottomBar({required this.page, required this.onSelect, required this.onWrite});
  final ShellPage page;
  final ValueChanged<ShellPage> onSelect;
  final VoidCallback onWrite;

  static const _tabs = [
    (ShellPage.home, Icons.home_outlined, Icons.home, 'Ana Sayfa'),
    (ShellPage.letters, Icons.mail_outline, Icons.mail, 'Mektuplarım'),
    (ShellPage.campaigns, Icons.local_offer_outlined, Icons.local_offer, 'Kampanyalar'),
    (ShellPage.account, Icons.person_outline, Icons.person, 'Hesabım'),
  ];

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      decoration: BoxDecoration(
        color: Brand.card,
        border: Border(top: BorderSide(color: Brand.line)),
        boxShadow: const [BoxShadow(color: Color(0x14000000), blurRadius: 8, offset: Offset(0, -2))],
      ),
      child: SafeArea(
        top: false,
        child: SizedBox(
          height: 62,
          child: Row(children: [
            for (final (i, (p, icon, selectedIcon, label)) in _tabs.indexed) ...[
              // Mektuplarım ile Kampanyalar arasında: Mektup Yaz.
              if (i == 2) Expanded(child: _WriteTab(onTap: onWrite)),
              Expanded(
                child: _BottomTab(
                  icon: page == p ? selectedIcon : icon,
                  label: label,
                  selected: page == p,
                  onTap: () => onSelect(p),
                ),
              ),
            ],
          ]),
        ),
      ),
    );
  }
}

/// Alt menünün ortasındaki "Mektup Yaz": bordo yuvarlak düğme (sayfa değil, düzenleyiciyi açar).
class _WriteTab extends StatelessWidget {
  const _WriteTab({required this.onTap});
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      button: true,
      label: 'Mektup Yaz',
      excludeSemantics: true,
      child: InkWell(
        onTap: onTap,
        child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
          Container(
            width: 40,
            height: 30,
            decoration: BoxDecoration(
              color: Brand.burgundy,
              borderRadius: BorderRadius.circular(15),
              boxShadow: [BoxShadow(color: Brand.burgundy.withValues(alpha: 0.35), blurRadius: 6, offset: const Offset(0, 2))],
            ),
            child: Icon(Icons.edit_outlined, size: 20, color: Brand.dark ? const Color(0xFF1C1F28) : Colors.white),
          ),
          const SizedBox(height: 3),
          Text('Mektup Yaz',
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(fontSize: 12, color: Brand.burgundy, fontWeight: FontWeight.w700)),
        ]),
      ),
    );
  }
}

class _BottomTab extends StatelessWidget {
  const _BottomTab({required this.icon, required this.label, required this.selected, required this.onTap});
  final IconData icon;
  final String label;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final color = selected ? Brand.burgundy : Brand.muted;
    return Semantics(
      selected: selected,
      button: true,
      child: InkWell(
        onTap: onTap,
        child: Column(mainAxisAlignment: MainAxisAlignment.center, children: [
          AnimatedContainer(
            duration: const Duration(milliseconds: 180),
            padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 3),
            decoration: BoxDecoration(
              color: selected ? Brand.burgundy.withValues(alpha: Brand.dark ? 0.22 : 0.1) : Colors.transparent,
              borderRadius: BorderRadius.circular(14),
            ),
            child: Icon(icon, color: color, size: 24),
          ),
          const SizedBox(height: 3),
          Text(label,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: TextStyle(fontSize: 12, color: color, fontWeight: selected ? FontWeight.w700 : FontWeight.w500)),
        ]),
      ),
    );
  }
}
