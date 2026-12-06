import 'package:flutter/material.dart';

import '../../api/models.dart';
import '../../state/session.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';
import 'letter_detail_screen.dart';
import 'letter_editor_screen.dart';
import '../site_menu.dart';

class LettersScreen extends StatefulWidget {
  const LettersScreen({super.key});

  @override
  State<LettersScreen> createState() => LettersScreenState();
}

class LettersScreenState extends State<LettersScreen> {
  Future<List<LetterSummary>>? _future;
  int _version = -1;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    // Ödeme, kayıt veya iptal sonrası Session.lettersChanged() listeyi yeniler.
    final session = AppScope.of(context);
    if (session.lettersVersion != _version) {
      _version = session.lettersVersion;
      _future = session.api.letters();
    }
  }

  Future<void> _reload() async {
    final f = AppScope.read(context).api.letters();
    setState(() {
      _future = f;
    });
    await f.catchError((_) => <LetterSummary>[]);
  }

  Future<void> _open(String id, {bool checkout = false}) async {
    await Navigator.of(context)
        .push(MaterialPageRoute(builder: (_) => LetterDetailScreen(letterId: id, openCheckout: checkout)));
  }

  /// Yeni mektup (menüdeki "Mektup Yaz" de bunu çağırır).
  Future<void> write() => _afterEditor(
      Navigator.of(context).push<EditorOutcome>(MaterialPageRoute(builder: (_) => const LetterEditorScreen())));

  /// Taslak doğrudan düzenleme ekranında açılır (ekstralar, fotoğraf / belge ve ödeme orada);
  /// ödenmiş / postadaki mektuplar mektup ekranında (takip, iptal, yorum).
  Future<void> _openLetter(LetterSummary summary) async {
    if (summary.status != 'Draft') return _open(summary.id);
    final Letter letter;
    try {
      letter = await AppScope.read(context).api.letter(summary.id);
    } catch (e) {
      if (mounted) showMessage(context, errorText(e), error: true);
      return;
    }
    if (!mounted) return;
    // Bu arada ödenmiş olabilir: düzenlenemiyorsa mektup ekranı.
    if (!letter.isEditable) return _open(letter.id);
    await _afterEditor(
        Navigator.of(context).push<EditorOutcome>(MaterialPageRoute(builder: (_) => LetterEditorScreen(letter: letter))));
  }

  /// Düzenleyiciden dönülünce: ödeme yapıldıysa mektup ekranı açılır; taslak kaydedildiyse listede kalınır.
  Future<void> _afterEditor(Future<EditorOutcome?> editor) async {
    final outcome = await editor;
    if (!mounted) return;
    AppScope.read(context).lettersChanged();
    if (outcome != null && !outcome.letter.isEditable) await _open(outcome.letter.id);
  }

  @override
  Widget build(BuildContext context) {
    final me = AppScope.of(context).me;
    // Web'deki Mektuplarım sayfası: başlık ve yanında "+ Yeni Mektup".
    final heading = PageHeading(
      'Mektuplarım',
      subtitle: me == null ? null : 'Merhaba ${me.firstName} 👋',
      action: FilledButton(
        style: FilledButton.styleFrom(minimumSize: const Size(0, 42), padding: const EdgeInsets.symmetric(horizontal: 14)),
        onPressed: write,
        child: const Text('+ Yeni Mektup'),
      ),
    );
    return Scaffold(
      appBar: SiteAppBar.brand(actions: const [SiteMenuButton()]),
      body: RefreshIndicator(
        onRefresh: _reload,
        child: AsyncView<List<LetterSummary>>(
          future: _future,
          onRetry: _reload,
          builder: (context, letters) {
            if (letters.isEmpty) {
              return ListView(padding: const EdgeInsets.fromLTRB(16, 20, 16, 24), children: [
                heading,
                Card(
                  child: Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 36),
                    child: Column(children: [
                      const Text('✉️', style: TextStyle(fontSize: 34)),
                      const SizedBox(height: 12),
                      Text('Henüz bir mektubunuz yok.', textAlign: TextAlign.center, style: TextStyle(color: Brand.muted, fontSize: 16)),
                      const SizedBox(height: 16),
                      OutlinedButton(
                        style: OutlinedButton.styleFrom(
                            foregroundColor: Brand.burgundy, side: BorderSide(color: Brand.burgundy)),
                        onPressed: write,
                        child: const Text('İlk mektubunu yaz'),
                      ),
                    ]),
                  ),
                ),
              ]);
            }
            return ListView.separated(
              padding: const EdgeInsets.fromLTRB(16, 20, 16, 24),
              itemCount: letters.length + 1,
              separatorBuilder: (_, i) => SizedBox(height: i == 0 ? 0 : 10),
              itemBuilder: (context, i) => i == 0
                  ? heading
                  : _LetterTile(letter: letters[i - 1], onTap: () => _openLetter(letters[i - 1])),
            );
          },
        ),
      ),
    );
  }
}

class _LetterTile extends StatelessWidget {
  const _LetterTile({required this.letter, required this.onTap});
  final LetterSummary letter;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final icon = switch (letter.recipientType) {
      'Soldier' => Icons.military_tech_outlined,
      'Inmate' => Icons.account_balance_outlined,
      _ => Icons.favorite_border,
    };
    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
            CircleAvatar(
              backgroundColor: Brand.paper2,
              foregroundColor: Brand.burgundy,
              child: Icon(icon, size: 20),
            ),
            const SizedBox(width: 12),
            Expanded(
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                Row(children: [
                  Expanded(
                    child: Text(letter.recipientName,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 16)),
                  ),
                  StatusChip(status: letter.status, label: letter.statusLabel),
                ]),
                const SizedBox(height: 4),
                Text(
                    letter.preview.isEmpty
                        ? '(Mektup metni henüz yazılmadı)'
                        : letter.preview.replaceAll(RegExp(r'\s+'), ' '),
                    maxLines: 2, overflow: TextOverflow.ellipsis, style: TextStyle(color: Brand.muted)),
                const SizedBox(height: 6),
                Row(children: [
                  Text(dateText(letter.updatedAt), style: TextStyle(color: Brand.muted, fontSize: 12)),
                  if (letter.trackingCode != null) ...[
                    const Spacer(),
                    Icon(Icons.local_shipping_outlined, size: 14, color: Brand.muted),
                    const SizedBox(width: 4),
                    Text(letter.trackingCode!, style: TextStyle(color: Brand.muted, fontSize: 12)),
                  ],
                ]),
              ]),
            ),
          ]),
        ),
      ),
    );
  }
}
