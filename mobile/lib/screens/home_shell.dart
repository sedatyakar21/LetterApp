import 'package:flutter/material.dart';

import 'account/account_screen.dart';
import 'campaigns/campaigns_screen.dart';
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
  ShellPage _page = ShellPage.letters;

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
      // Mektuplarım dışındaki bir sayfadayken geri tuşu önce Mektuplarım'a döner (web'de ana sayfa gibi).
      child: PopScope(
        canPop: _page == ShellPage.letters,
        onPopInvokedWithResult: (didPop, _) {
          if (!didPop) _select(ShellPage.letters);
        },
        child: IndexedStack(index: _page.index, children: [
          LettersScreen(key: _letters),
          const CampaignsScreen(),
          const TrackingScreen(),
          const AccountScreen(),
        ]),
      ),
    );
  }
}
