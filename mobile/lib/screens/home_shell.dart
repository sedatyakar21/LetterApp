import 'package:flutter/material.dart';

import 'account/account_screen.dart';
import 'campaigns/campaigns_screen.dart';
import 'home_screen.dart';
import 'letters/letters_screen.dart';
import 'site_menu.dart';
import 'tracking_screen.dart';

/// Ana ekran. Web sitesindeki gibi alt menü yok: sayfalar üst çubuktaki ☰ menüsünden ([SiteMenuButton]) seçilir.
class HomeShell extends StatefulWidget {
  const HomeShell({super.key});

  @override
  State<HomeShell> createState() => _HomeShellState();
}

class _HomeShellState extends State<HomeShell> {
  final _letters = GlobalKey<LettersScreenState>();
  // Giriş sonrası web sitesindeki gibi ana sayfa açılır.
  ShellPage _page = ShellPage.home;

  void _select(ShellPage page) => setState(() => _page = page);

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
        child: IndexedStack(index: _page.index, children: [
          const HomeScreen(),
          LettersScreen(key: _letters),
          const CampaignsScreen(),
          const TrackingScreen(),
          const AccountScreen(),
        ]),
      ),
    );
  }
}
