import 'package:flutter/material.dart';

import '../../api/models.dart';
import '../../state/session.dart';
import '../../state/store_review.dart';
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

  /// Kullanıcının seçtiği sekme (true: Gönderilenler). Seçilmediyse liste içeriğine göre açılır.
  bool? _showSent;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    // Ödeme, kayıt veya iptal sonrası Session.lettersChanged() listeyi yeniler.
    final session = AppScope.of(context);
    if (session.lettersVersion != _version) {
      _version = session.lettersVersion;
      _future = session.api.letters();
      _askReviewIfDelivered(_future!);
    }
  }

  /// Teslim edilmiş mektubu olan müşteriye mağaza puanlama penceresi (StoreReview kendi sıklık sınırını uygular).
  void _askReviewIfDelivered(Future<List<LetterSummary>> letters) {
    letters.then((list) {
      if (mounted && list.any((l) => l.status == 'Delivered')) StoreReview.askAfterDelivery();
    }).catchError((_) {});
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

  bool _writing = false;

  /// Bu ekranda silinen mektuplar (liste sunucudan yeniden gelene kadar gizlenir).
  final _removed = <String>{};

  /// Yeni mektup (menüdeki "Mektup Yaz" de bunu çağırır). Yarım kalmış taslak varsa web'deki gibi önce sorulur:
  /// taslağa devam mı, yeni mektup mu?
  Future<void> write() async {
    if (_writing) return; // art arda dokunuşta iki pencere açılmasın
    _writing = true;
    try {
      final session = AppScope.read(context);
      List<LetterSummary> drafts = const [];
      try {
        drafts = (await session.api.letters()).where((l) => l.status == 'Draft').toList();
      } catch (_) {
        // Liste alınamazsa uyarısız devam edilir; yeni mektup yazmak engellenmez.
      }
      if (!mounted) return;
      if (drafts.isNotEmpty) {
        final choice = await showDialog<_DraftChoice>(context: context, builder: (_) => _DraftDialog(count: drafts.length));
        if (!mounted || choice == null) return;
        if (choice == _DraftChoice.continueDraft) {
          if (drafts.length == 1) return await _openLetter(drafts.first);
          // Birden fazla taslak: listede Gönderilmeyenler sekmesi açılır.
          setState(() => _showSent = false);
          return;
        }
      }
      await _afterEditor(
          Navigator.of(context).push<EditorOutcome>(MaterialPageRoute(builder: (_) => const LetterEditorScreen())));
    } finally {
      _writing = false;
    }
  }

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

  /// Listeden silme (taslak, teslim edilen veya iptal edilen mektup; sunucudaki Letter.CanDelete ile aynı kural).
  /// Taslaklar doğrudan düzenleyicide açıldığından mektup ekranındaki silme menüsüne ulaşılamıyordu.
  /// Onaylanıp silinince true döner (kaydırarak silmede kart listeden kalkar).
  Future<bool> _delete(LetterSummary l) async {
    final draft = l.status == 'Draft';
    if (!await confirm(context,
        title: draft ? 'Taslak silinsin mi?' : 'Mektup silinsin mi?',
        message: draft
            ? '${l.recipientName} için yazdığınız taslak silinir. Bu işlem geri alınamaz.'
            : '${l.recipientName} mektubu listenizden kaldırılır. Bu işlem geri alınamaz.',
        ok: 'Sil',
        danger: true)) {
      return false;
    }
    if (!mounted) return false;
    final session = AppScope.read(context);
    try {
      await session.api.deleteLetter(l.id);
    } catch (e) {
      if (mounted) showMessage(context, errorText(e), error: true);
      return false;
    }
    if (!mounted) return true;
    // Liste yeniden gelene kadar da görünmesin (kaydırılarak kaldırılan kart ağaçta kalmamalı).
    setState(() => _removed.add(l.id));
    showMessage(context, draft ? 'Taslak silindi.' : 'Mektup silindi.');
    session.lettersChanged();
    return true;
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
          builder: (context, all) {
            final letters = all.where((l) => !_removed.contains(l.id)).toList();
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
            // Web'deki gibi iki sekme. Gönderilenler: ödemesi alınıp yola çıkanlar (basım, kargo, teslim);
            // Gönderilmeyenler: taslaklar, ödemesi beklenenler ve iptal edilenler.
            final sent = letters.where((l) => isSentStatus(l.status)).toList();
            final unsent = letters.where((l) => !isSentStatus(l.status)).toList();
            // Seçim yapılmadıysa yarım kalmış mektup varsa önce o sekme açılır.
            final showSent = _showSent ?? unsent.isEmpty;
            final shown = showSent ? sent : unsent;
            return ListView(
              padding: const EdgeInsets.fromLTRB(16, 20, 16, 24),
              children: [
                heading,
                SegmentedButton<bool>(
                  showSelectedIcon: false,
                  expandedInsets: EdgeInsets.zero,
                  segments: [
                    ButtonSegment(value: false, label: _TabLabel('Gönderilmeyenler', unsent.length)),
                    ButtonSegment(value: true, label: _TabLabel('Gönderilenler', sent.length)),
                  ],
                  selected: {showSent},
                  onSelectionChanged: (v) => setState(() => _showSent = v.first),
                ),
                const SizedBox(height: 12),
                if (shown.isEmpty)
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.symmetric(horizontal: 20, vertical: 28),
                      child: Text(
                        showSent ? 'Henüz gönderilmiş bir mektubunuz yok.' : 'Bekleyen mektubunuz yok, hepsi yola çıktı. 💌',
                        textAlign: TextAlign.center,
                        style: TextStyle(color: Brand.muted, fontSize: 15),
                      ),
                    ),
                  )
                else ...[
                  Text(
                    showSent
                        ? 'Ödemesi alınıp basıma, kargoya verilen ve teslim edilen mektuplarınız.'
                        : 'Taslaklar, ödemesi tamamlanmamış ve iptal edilen mektuplarınız.',
                    style: TextStyle(color: Brand.muted, fontSize: 13),
                  ),
                  for (final l in shown) ...[
                    const SizedBox(height: 10),
                    if (canDeleteStatus(l.status))
                      // Sola kaydırarak da silinebilir (önce onay sorulur).
                      Dismissible(
                        key: ValueKey('letter-${l.id}'),
                        direction: DismissDirection.endToStart,
                        confirmDismiss: (_) => _delete(l),
                        background: Container(
                          alignment: Alignment.centerRight,
                          padding: const EdgeInsets.only(right: 20),
                          decoration: BoxDecoration(
                              color: Theme.of(context).colorScheme.error, borderRadius: BorderRadius.circular(12)),
                          child: const Row(mainAxisSize: MainAxisSize.min, children: [
                            Icon(Icons.delete_outline, color: Colors.white),
                            SizedBox(width: 6),
                            Text('Sil', style: TextStyle(color: Colors.white, fontWeight: FontWeight.w700)),
                          ]),
                        ),
                        child: _LetterTile(letter: l, onTap: () => _openLetter(l), onDelete: () => _delete(l)),
                      )
                    else
                      _LetterTile(letter: l, onTap: () => _openLetter(l)),
                  ],
                ],
              ],
            );
          },
        ),
      ),
    );
  }
}

/// Ödemesi alınıp yola çıkmış mektup mu (web'deki Mektuplarım sayfasıyla aynı ayrım).
bool isSentStatus(String status) => const {'Paid', 'InProduction', 'Shipped', 'Delivered'}.contains(status);

/// Silinebilir mi (sunucudaki Letter.CanDelete ile aynı): taslak, teslim edilen veya iptal edilen mektup.
bool canDeleteStatus(String status) => const {'Draft', 'Delivered', 'Cancelled'}.contains(status);

enum _DraftChoice { continueDraft, newLetter }

/// Yeni mektup açılırken yarım kalmış taslak uyarısı (web'deki "Yarım kalmış mektubunuz var" penceresi).
class _DraftDialog extends StatelessWidget {
  const _DraftDialog({required this.count});
  final int count;

  @override
  Widget build(BuildContext context) {
    final one = count == 1;
    return AlertDialog(
      title: Text(one ? '📝 Yarım kalmış bir mektubunuz var' : '📝 Yarım kalmış $count mektubunuz var'),
      content: Text(
        '${one ? 'Daha önce yazmaya başladığınız mektup' : 'Daha önce yazmaya başladığınız mektuplar'} '
        'Mektuplarım\'da taslak olarak duruyor. Kaldığınız yerden devam edebilir ya da yeni bir mektup yazabilirsiniz.',
      ),
      actions: [
        OutlinedButton(
          style: OutlinedButton.styleFrom(foregroundColor: Brand.burgundy, side: BorderSide(color: Brand.burgundy)),
          onPressed: () => Navigator.of(context).pop(_DraftChoice.continueDraft),
          child: Text(one ? 'Taslağa devam et' : 'Taslaklarıma git'),
        ),
        FilledButton(
          onPressed: () => Navigator.of(context).pop(_DraftChoice.newLetter),
          child: const Text('Yeni mektup yaz'),
        ),
      ],
    );
  }
}

/// Sekme başlığı: ad ve yanında mektup sayısı.
class _TabLabel extends StatelessWidget {
  const _TabLabel(this.text, this.count);
  final String text;
  final int count;

  @override
  Widget build(BuildContext context) {
    return Row(mainAxisSize: MainAxisSize.min, children: [
      Flexible(child: Text(text, maxLines: 1, overflow: TextOverflow.ellipsis)),
      const SizedBox(width: 6),
      Container(
        padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 1),
        decoration: BoxDecoration(color: Brand.muted.withValues(alpha: 0.18), borderRadius: BorderRadius.circular(10)),
        child: Text('$count', style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700)),
      ),
    ]);
  }
}

class _LetterTile extends StatelessWidget {
  const _LetterTile({required this.letter, required this.onTap, this.onDelete});
  final LetterSummary letter;
  final VoidCallback onTap;

  /// Verilirse kartın altında çöp kutusu düğmesi görünür (silinebilir mektuplar).
  final VoidCallback? onDelete;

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
                if (letter.canReview) ...[
                  const SizedBox(height: 6),
                  Container(
                    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                    decoration: BoxDecoration(color: const Color(0xFFFFF3CD), borderRadius: BorderRadius.circular(12)),
                    child: Text(
                        (AppScope.of(context).settings?.reviewReward ?? 0) > 0 ? '⭐ Yorum yaz, MektupPuan kazan' : '⭐ Yorum yaz',
                        style: const TextStyle(color: Color(0xFF7A5A00), fontSize: 12, fontWeight: FontWeight.w600)),
                  ),
                ],
                const SizedBox(height: 6),
                Row(children: [
                  Text(dateText(letter.updatedAt), style: TextStyle(color: Brand.muted, fontSize: 12)),
                  if (letter.trackingCode != null) ...[
                    const Spacer(),
                    Icon(Icons.local_shipping_outlined, size: 14, color: Brand.muted),
                    const SizedBox(width: 4),
                    Text(letter.trackingCode!, style: TextStyle(color: Brand.muted, fontSize: 12)),
                  ],
                  if (onDelete != null) ...[
                    if (letter.trackingCode == null) const Spacer() else const SizedBox(width: 8),
                    SizedBox(
                      height: 28,
                      child: TextButton.icon(
                        style: TextButton.styleFrom(
                          foregroundColor: Theme.of(context).colorScheme.error,
                          padding: const EdgeInsets.symmetric(horizontal: 6),
                          visualDensity: VisualDensity.compact,
                          tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                        ),
                        onPressed: onDelete,
                        icon: const Icon(Icons.delete_outline, size: 18),
                        label: const Text('Sil', style: TextStyle(fontSize: 13)),
                      ),
                    ),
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
