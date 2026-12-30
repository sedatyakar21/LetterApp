import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:image_picker/image_picker.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../api/models.dart';
import '../../state/session.dart';
import '../../state/store_review.dart';
import '../../ui/address_fields.dart';
import '../../ui/common.dart';
import '../../ui/letter_style.dart';
import '../../ui/photo_picking.dart';
import '../../ui/photo_viewer.dart';
import '../../ui/theme.dart';
import 'checkout_screen.dart';
import 'letter_editor_screen.dart';
import 'payment_flow.dart';
import 'payment_step.dart' show BankInfo;

class LetterDetailScreen extends StatefulWidget {
  const LetterDetailScreen({super.key, required this.letterId, this.openCheckout = false});
  final String letterId;
  final bool openCheckout;

  @override
  State<LetterDetailScreen> createState() => _LetterDetailScreenState();
}

class _LetterDetailScreenState extends State<LetterDetailScreen> {
  Future<Letter>? _future;
  Letter? _letter;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
    if (widget.openCheckout) {
      WidgetsBinding.instance.addPostFrameCallback((_) => _checkout());
    }
  }

  void _load() {
    final f = AppScope.read(context).api.letter(widget.letterId);
    f.then((l) {
      if (mounted) setState(() => _letter = l);
      if (l.status == 'Delivered') StoreReview.askAfterDelivery();
    }).catchError((_) {});
    // initState'ten çağrıldığında setState gerekmez; sonraki yenilemelerde ekranı günceller.
    if (_future == null) {
      _future = f;
    } else {
      setState(() {
        _future = f;
      });
    }
  }

  void _show(Letter l) {
    setState(() => _letter = l);
    AppScope.read(context).lettersChanged();
  }

  /// İşlem çalışırken düğmeleri kilitler; hata olursa mesaj gösterir.
  Future<void> _run(Future<void> Function() action) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      await action();
    } catch (e) {
      if (mounted) showMessage(context, errorText(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// Fatura kısa süreli bir bağlantıyla telefonun tarayıcısında / PDF görüntüleyicisinde açılır.
  Future<void> _openInvoice(LetterInvoice invoice) => _run(() async {
        final url = await AppScope.read(context).api.invoiceLink(widget.letterId, invoice.id);
        if (!await launchUrl(Uri.parse(url), mode: LaunchMode.externalApplication) && mounted) {
          showMessage(context, 'Fatura açılamadı. Lütfen tekrar deneyin.', error: true);
        }
      });

  Widget _invoices(Letter l) => SectionCard(
        title: l.invoices.length > 1 ? 'Faturalar' : 'Fatura',
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (l.invoices.isEmpty)
            Text('Faturanız hazırlanınca burada görünecek.', style: TextStyle(color: Brand.muted)),
          for (final inv in l.invoices)
            ListTile(
              contentPadding: EdgeInsets.zero,
              leading: Icon(
                  switch (inv.format) {
                    'PDF' => Icons.picture_as_pdf_outlined,
                    'Görsel' => Icons.image_outlined,
                    _ => Icons.receipt_long_outlined,
                  },
                  color: Brand.navy),
              title: Text(inv.fileName, maxLines: 1, overflow: TextOverflow.ellipsis),
              subtitle: Text('${inv.format} · ${dateText(inv.addedAt)} · görüntülemek için dokunun'),
              trailing: const Icon(Icons.open_in_new, size: 20),
              onTap: _busy ? null : () => _openInvoice(inv),
            ),
        ]),
      );

  Future<void> _edit() async {
    final outcome = await Navigator.of(context)
        .push<EditorOutcome>(MaterialPageRoute(builder: (_) => LetterEditorScreen(letter: _letter)));
    if (!mounted) return;
    // Kaydetmeden çıkılsa da düzenleyicide fotoğraf / belge eklenmiş ya da taslak kaydedilmiş olabilir: yeniden yükle.
    if (outcome == null) {
      _load();
      return;
    }
    setState(() => _letter = outcome.letter);
    if (outcome.checkout) await _checkout();
  }

  Future<void> _checkout({bool alreadyConfirmed = false}) async {
    await Navigator.of(context).push<bool>(MaterialPageRoute(
        builder: (_) => CheckoutScreen(
            letterId: widget.letterId, recipientType: _letter!.recipientType, alreadyConfirmed: alreadyConfirmed)));
    if (mounted) _load();
  }

  Future<void> _resumePayment(PendingPayment p) async {
    final (outcome, reason) = await PaymentFlow.complete(context,
        merchantOid: p.merchantOid, amount: p.amount, formUrl: p.formUrl, simulation: p.simulation);
    if (!mounted) return;
    AppScope.read(context).lettersChanged();
    _load();
    if (outcome == PaymentOutcome.succeeded) showMessage(context, 'Ödemeniz alındı! Mektubunuz ilk iş gününde postaya verilecek.');
    if (outcome == PaymentOutcome.failed) showMessage(context, reason ?? 'Ödeme alınamadı.', error: true);
  }

  Future<void> _abandon() async {
    if (!await confirm(context,
        title: 'Ödemeden vazgeçilsin mi?',
        message: 'Mektubunuz tekrar düzenlenebilir hale gelir; ayrılan puanlar iade edilir.',
        ok: 'Evet, vazgeç',
        cancel: 'Hayır')) {
      return;
    }
    await _run(() async => _show(await AppScope.read(context).api.abandonPayment(widget.letterId)));
  }

  /// Havale siparişinden vazgeçip başka yöntemle ödeme: sipariş geri alınır ve doğrudan ödeme ekranı açılır
  /// (yöntem seçimi kartla başlar; müşteri mektup detayında kalıp yeniden "Ödemeye geç"e basmak zorunda kalmaz).
  Future<void> _switchFromBankTransfer() async {
    if (!await confirm(context,
        title: 'Başka yöntemle ödensin mi?',
        message: 'Havale siparişiniz geri alınır ve ödeme ekranı açılır; ayrılan puanlar iade edilir. '
            'Havaleyi zaten gönderdiyseniz vazgeçmeyin.',
        ok: 'Evet, yöntem seç',
        cancel: 'Hayır')) {
      return;
    }
    var abandoned = false;
    await _run(() async {
      _show(await AppScope.read(context).api.abandonPayment(widget.letterId));
      abandoned = true;
    });
    // Onaylar havale siparişinde işaretlendi ve mektup değişmedi: yeniden sorulmaz.
    if (abandoned && mounted) await _checkout(alreadyConfirmed: true);
  }

  Future<void> _cancel() async {
    if (!await confirm(context,
        title: 'Mektup iptal edilsin mi?',
        message: 'Ödemeniz iade edilir ve mektup gönderilmez. Bu işlem geri alınamaz.',
        ok: 'Evet, iptal et',
        cancel: 'Hayır',
        danger: true)) {
      return;
    }
    await _run(() async {
      _show(await AppScope.read(context).api.cancelLetter(widget.letterId));
      if (mounted) showMessage(context, 'Mektubunuz iptal edildi.');
    });
  }

  Future<void> _delete() async {
    final draft = _letter?.status == 'Draft';
    if (!await confirm(context,
        title: draft ? 'Taslak silinsin mi?' : 'Mektup silinsin mi?',
        message: draft
            ? 'Taslak silinir. Bu işlem geri alınamaz.'
            : 'Mektup listenizden kaldırılır. Bu işlem geri alınamaz.',
        ok: 'Sil',
        danger: true)) {
      return;
    }
    await _run(() async {
      final session = AppScope.read(context);
      await session.api.deleteLetter(widget.letterId);
      session.lettersChanged();
      if (mounted) Navigator.of(context).pop();
    });
  }

  Future<void> _changeAddress() async {
    final controllers = AddressControllers(_letter!.recipientAddress);
    final isInmate = _letter!.recipientType == 'Inmate';
    final fatherName = TextEditingController(text: _letter!.recipientFatherName ?? '');
    final ward = TextEditingController(text: _letter!.recipientWard ?? '');
    final form = GlobalKey<FormState>();
    final address = await showModalBottomSheet<Address>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (c) => Padding(
        padding: EdgeInsets.fromLTRB(20, 0, 20, MediaQuery.of(c).viewInsets.bottom + 20),
        child: Form(
          key: form,
          child: SingleChildScrollView(
            child: Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Text(isInmate ? 'Alıcı bilgilerini değiştir' : 'Alıcı adresini değiştir',
                  style: Theme.of(c).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700)),
              const SizedBox(height: 4),
              Text('Mektup postaya verilmeden önce değiştirilebilir.', style: TextStyle(color: Brand.muted)),
              const SizedBox(height: 16),
              AddressFields(controllers: controllers, prisonMode: isInmate),
              if (isInmate) ...[
                const SizedBox(height: 12),
                Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Expanded(
                    flex: 3,
                    child: TextFormField(
                      controller: fatherName,
                      maxLength: 60,
                      textCapitalization: TextCapitalization.words,
                      decoration: const InputDecoration(labelText: 'Alıcının baba adı', counterText: ''),
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    flex: 2,
                    child: TextFormField(
                      controller: ward,
                      maxLength: 30,
                      textCapitalization: TextCapitalization.characters,
                      decoration: const InputDecoration(labelText: 'Koğuş no', hintText: 'Ör. B-12', counterText: ''),
                    ),
                  ),
                ]),
              ],
              const SizedBox(height: 16),
              FilledButton(
                onPressed: () {
                  if (form.currentState!.validate()) Navigator.pop(c, controllers.value);
                },
                child: Text(isInmate ? 'Bilgileri kaydet' : 'Adresi kaydet'),
              ),
            ]),
          ),
        ),
      ),
    );
    final inmate = isInmate ? (fatherName: fatherName.text.trim(), ward: ward.text.trim()) : null;
    controllers.dispose();
    fatherName.dispose();
    ward.dispose();
    if (address == null || !mounted) return;
    await _run(() async {
      _show(await AppScope.read(context).api.changeAddress(widget.letterId, address, inmate: inmate));
      if (mounted) showMessage(context, isInmate ? 'Alıcı bilgileri güncellendi.' : 'Alıcı adresi güncellendi.');
    });
  }

  Future<void> _addPhoto(ImageSource source) async {
    final settings = AppScope.read(context).settings!;
    final remaining = settings.maxPhotos - (_letter?.photos.length ?? 0);
    if (remaining <= 0) {
      showMessage(context, 'En fazla ${settings.maxPhotos} fotoğraf eklenebilir.', error: true);
      return;
    }
    final files = await pickPhotos(source, remaining: remaining);
    if (files.isEmpty || !mounted) return;
    await _run(() async {
      final result = await uploadPhotos(files, settings.maxPhotoBytes, (bytes, name) async {
        _show(await AppScope.read(context).api.addPhoto(widget.letterId, bytes, name));
      });
      if (mounted) showMessage(context, result.message, error: result.added == 0);
    });
  }

  Future<void> _removePhoto(Photo p) async {
    if (!await confirm(context, title: 'Fotoğraf kaldırılsın mı?', message: p.fileName, ok: 'Kaldır', danger: true)) return;
    await _run(() async => _show(await AppScope.read(context).api.removePhoto(widget.letterId, p.id)));
  }

  static const _documentExtensions = ['pdf', 'jpg', 'jpeg', 'png'];

  /// Dosyalardan PDF / JPG / PNG belge seçer.
  Future<void> _pickDocumentFile() async {
    final PlatformFile? file;
    try {
      file = await FilePicker.pickFile(type: FileType.custom, allowedExtensions: _documentExtensions);
    } catch (_) {
      if (mounted) showMessage(context, 'Dosya seçilemedi.', error: true);
      return;
    }
    if (file == null || !mounted) return;
    final ext = (file.extension ?? '').toLowerCase();
    if (!_documentExtensions.contains(ext)) {
      showMessage(context, 'Sadece PDF, JPG veya PNG belge yükleyebilirsiniz.', error: true);
      return;
    }
    await _uploadDocument(await file.readAsBytes(), file.name);
  }

  /// Kâğıt belgeyi kamerayla çeker (JPG olarak yüklenir).
  Future<void> _scanDocument() async {
    final photo = await ImagePicker().pickImage(source: ImageSource.camera, maxWidth: 2480, maxHeight: 3508, imageQuality: 90);
    if (photo == null || !mounted) return;
    var name = photo.name;
    if (!RegExp(r'\.(jpe?g|png)$', caseSensitive: false).hasMatch(name)) name = '$name.jpg';
    await _uploadDocument(await photo.readAsBytes(), name);
  }

  Future<void> _uploadDocument(List<int> bytes, String name) async {
    if (!mounted) return;
    final settings = AppScope.read(context).settings!;
    if (bytes.length > settings.maxDocumentBytes) {
      showMessage(context, 'Belge boyutu en fazla ${settings.maxDocumentBytes ~/ (1024 * 1024)} MB olabilir.', error: true);
      return;
    }
    await _run(() async {
      _show(await AppScope.read(context).api.addDocument(widget.letterId, bytes, name));
      if (mounted) showMessage(context, 'Belge eklendi. Mektubunuzla birlikte basılıp zarfa konacak.');
    });
  }

  Future<void> _removeDocument(LetterDocument d) async {
    if (!await confirm(context, title: 'Belge kaldırılsın mı?', message: d.fileName, ok: 'Kaldır', danger: true)) return;
    await _run(() async => _show(await AppScope.read(context).api.removeDocument(widget.letterId, d.id)));
  }

  /// Görsel belgeyi tam ekran gösterir (PDF'ler uygulama içinde açılmaz; dosya adı listelenir).
  void _previewDocument(LetterDocument d) {
    final client = AppScope.read(context).api.client;
    showDialog<void>(
      context: context,
      builder: (c) => Dialog(
        insetPadding: const EdgeInsets.all(12),
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          ListTile(
            title: Text(d.fileName, maxLines: 1, overflow: TextOverflow.ellipsis),
            trailing: IconButton(icon: const Icon(Icons.close), onPressed: () => Navigator.pop(c)),
          ),
          Flexible(
            child: InteractiveViewer(
              child: Image.network(client.absolute(d.url), headers: client.authHeaders, fit: BoxFit.contain,
                  errorBuilder: (_, _, _) => Padding(
                      padding: EdgeInsets.all(24), child: Icon(Icons.broken_image_outlined, color: Brand.muted, size: 48))),
            ),
          ),
        ]),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final l = _letter;
    return Scaffold(
      appBar: SiteAppBar(
        title: Text(l?.recipientName ?? 'Mektup'),
        actions: [
          if (l != null && (l.canChangeAddress || l.canCancel || l.canDelete))
            PopupMenuButton<String>(
              onSelected: (v) => switch (v) {
                'address' => _changeAddress(),
                'cancel' => _cancel(),
                'delete' => _delete(),
                _ => null,
              },
              itemBuilder: (_) => [
                if (l.canChangeAddress) const PopupMenuItem(value: 'address', child: Text('Alıcı adresini değiştir')),
                if (l.canCancel) const PopupMenuItem(value: 'cancel', child: Text('Mektubu iptal et')),
                if (l.canDelete)
                  PopupMenuItem(value: 'delete', child: Text(l.status == 'Draft' ? 'Taslağı sil' : 'Mektubu sil')),
              ],
            ),
        ],
        bottom: _busy ? const PreferredSize(preferredSize: Size.fromHeight(2), child: LinearProgressIndicator(minHeight: 2)) : null,
      ),
      body: l == null
          ? AsyncView<Letter>(future: _future, onRetry: _load, builder: (_, _) => const SizedBox())
          : RefreshIndicator(
              onRefresh: () async {
                _load();
                await _future?.catchError((_) => l);
              },
              // Tablet / yatay ekranda içerik ortada en çok 720 genişlikte kalır.
              child: LayoutBuilder(builder: (_, box) {
                final side = box.maxWidth > 752 ? (box.maxWidth - 720) / 2 : 16.0;
                return ListView(padding: EdgeInsets.fromLTRB(side, 8, side, 32), children: _sections(l));
              }),
            ),
      bottomNavigationBar: l != null && l.isEditable
          ? SafeArea(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
                child: Row(children: [
                  Expanded(
                    child: OutlinedButton.icon(
                        onPressed: _busy ? null : _edit, icon: const Icon(Icons.edit_outlined), label: const Text('Düzenle')),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    flex: 2,
                    child: FilledButton.icon(
                      onPressed: _busy || l.content.trim().isEmpty ? null : _checkout,
                      icon: const Icon(Icons.lock_outline),
                      label: const Text('Ödemeye Geç'),
                    ),
                  ),
                ]),
              ),
            )
          : null,
    );
  }

  List<Widget> _sections(Letter l) {
    final settings = AppScope.of(context).settings!;
    return [
      // Durum
      SectionCard(
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Wrap(
            alignment: WrapAlignment.spaceBetween,
            crossAxisAlignment: WrapCrossAlignment.center,
            spacing: 8,
            runSpacing: 6,
            children: [
              StatusChip(status: l.status, label: l.statusLabel),
              Text(dateText(l.createdAt), style: TextStyle(color: Brand.muted, fontSize: 12)),
            ],
          ),
          const SizedBox(height: 10),
          Text(_statusHint(l), style: TextStyle(color: Brand.ink)),
          if (l.trackingCode != null) ...[
            const SizedBox(height: 12),
            Row(children: [
              Icon(Icons.local_shipping_outlined, size: 18, color: Brand.navy),
              const SizedBox(width: 6),
              Expanded(
                child: SelectableText.rich(TextSpan(children: [
                  TextSpan(text: '${l.carrier ?? 'PTT'} takip no: ', style: TextStyle(color: Brand.muted)),
                  TextSpan(text: l.trackingCode!, style: const TextStyle(fontWeight: FontWeight.w700)),
                ])),
              ),
              IconButton(
                tooltip: 'Kopyala',
                visualDensity: VisualDensity.compact,
                icon: const Icon(Icons.copy, size: 18),
                onPressed: () {
                  Clipboard.setData(ClipboardData(text: l.trackingCode!));
                  showMessage(context, 'Takip numarası kopyalandı.');
                },
              ),
            ]),
            if (l.carrierLastMovement != null)
              Text(
                  'Son hareket: ${l.carrierLastMovement}${l.carrierLastMovementAt == null ? '' : ' · ${dateTimeText(l.carrierLastMovementAt!)}'}',
                  style: TextStyle(color: Brand.muted, fontSize: 13)),
          ],
        ]),
      ),
      if (l.isAwaitingPayment) ...[
        const SizedBox(height: 12),
        _pendingPayment(l),
      ],
      // Teslim edilip yorum yazılmamışsa yorum kartı en üstte: "teslim edildi" bildirimine dokunan müşteri aramadan bulsun.
      if (l.canReview) ...[
        const SizedBox(height: 12),
        _ReviewCard(letter: l, onSubmitted: _show),
      ],
      const SizedBox(height: 12),
      // Mektup önizlemesi
      _LetterPreview(letter: l, settings: settings),
      const SizedBox(height: 12),
      SectionCard(
        title: 'Zarf',
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Text('Alıcı', style: TextStyle(color: Brand.muted, fontSize: 12)),
          Text(l.recipientName, style: const TextStyle(fontWeight: FontWeight.w700)),
          if (l.recipientNote != null) Text(l.recipientNote!),
          if (l.recipientDetail != null) Text(l.recipientDetail!),
          Text(l.recipientAddress.toString()),
          const SizedBox(height: 10),
          Text('Gönderen', style: TextStyle(color: Brand.muted, fontSize: 12)),
          Text(l.senderName, style: const TextStyle(fontWeight: FontWeight.w700)),
          Text(l.senderAddress.toString()),
        ]),
      ),
      const SizedBox(height: 12),
      _photos(l, settings),
      if (l.isEditable || l.documents.isNotEmpty) ...[
        const SizedBox(height: 12),
        _documents(l, settings),
      ],
      if (l.paidAmount != null) ...[
        const SizedBox(height: 12),
        SectionCard(
          title: 'Ödeme',
          child: Column(children: [
            if (l.campaignDiscount > 0)
              InfoRow('🎁 ${l.campaignTitle ?? 'Kampanya'}', '−${money(l.campaignDiscount)}', valueColor: Brand.success),
            if (l.pointsDiscount > 0)
              InfoRow('MektupPuan (${number(l.pointsUsed)} puan)', '−${money(l.pointsDiscount)}', valueColor: Brand.success),
            InfoRow('Ödenen', money(l.paidAmount!), bold: true),
            if (l.paymentMethod != null) InfoRow('Yöntem', switch (l.paymentMethod) {
                'Mobile' => 'Mobil ödeme',
                'BankTransfer' => 'Havale / EFT',
                _ => 'Kart',
              }),
            // Puan mektup postaya verilince yazılır (web'deki sipariş detayıyla aynı); iptal edilende kazanılmaz.
            if (l.pointsToEarn > 0 && l.status != 'Cancelled')
              l.status == 'Shipped' || l.status == 'Delivered'
                  ? InfoRow('Kazanılan puan', '${number(l.pointsToEarn)} 🎁', valueColor: Brand.success)
                  : InfoRow('Kazanılacak puan', '${number(l.pointsToEarn)} (postaya verilince)'),
          ]),
        ),
      ],
      if (l.invoices.isNotEmpty || l.invoicePending) ...[
        const SizedBox(height: 12),
        _invoices(l),
      ],
      if (l.review != null) ...[
        const SizedBox(height: 12),
        _ReviewCard(letter: l, onSubmitted: _show),
      ],
      if (l.history.isNotEmpty) ...[
        const SizedBox(height: 12),
        SectionCard(
          title: 'Durum geçmişi',
          child: Timeline(items: [
            for (final h in l.history.reversed) (title: h.statusLabel, note: h.note, at: h.at, status: h.status),
          ]),
        ),
      ],
    ];
  }

  String _statusHint(Letter l) => switch (l.status) {
        'Draft' => l.content.trim().isEmpty
            ? 'Taslak. Mektubunuzu yazıp ödemeye geçebilirsiniz.'
            : 'Taslak hazır. Ödemeyi tamamladığınızda mektubunuz ilk iş gününde basılıp postaya verilir.',
        'AwaitingPayment' => 'Ödemeniz bekleniyor.',
        'Paid' => 'Ödemeniz alındı. Mektubunuz ilk iş gününde basılacak.',
        'InProduction' => 'Mektubunuz basılıyor ve zarflanıyor.',
        'Shipped' => 'Mektubunuz kayıtlı postayla yolda.',
        'Delivered' => 'Mektubunuz teslim edildi. 💌',
        'Cancelled' => 'Bu mektup iptal edildi.',
        _ => '',
      };

  Widget _pendingPayment(Letter l) {
    final p = l.pendingPayment;
    final bank = p?.bankTransfer;
    if (bank != null) {
      return Container(
        padding: const EdgeInsets.all(16),
        decoration: BoxDecoration(
          color: Brand.warnBg,
          borderRadius: BorderRadius.circular(16),
          border: Border.all(color: Brand.warnBorder),
        ),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Text('🏦 Havale / EFT bekleniyor', style: TextStyle(fontWeight: FontWeight.w700, color: Brand.warnTitle)),
          const SizedBox(height: 4),
          Text('Tutarı aşağıdaki hesaba gönderin; açıklamaya sipariş numaranızı yazın. Havale hesabımıza geçince '
              'ödemeniz onaylanır ve mektubunuz basıma alınır.', style: TextStyle(color: Brand.warnText)),
          const SizedBox(height: 10),
          BankInfo(
            bankName: bank.bankName,
            accountHolder: bank.accountHolder,
            iban: bank.iban,
            amount: bank.amount,
            discount: bank.discount,
            reference: bank.reference,
            note: bank.note,
            dueAt: bank.dueAt,
          ),
          const SizedBox(height: 12),
          OutlinedButton(onPressed: _busy ? null : _switchFromBankTransfer, child: const Text('Vazgeç, başka yöntemle öde')),
        ]),
      );
    }
    return Container(
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: Brand.warnBg,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: Brand.warnBorder),
      ),
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text('Ödeme tamamlanmadı', style: TextStyle(fontWeight: FontWeight.w700, color: Brand.warnTitle)),
        const SizedBox(height: 4),
        Text(
          p == null
              ? 'Ödeme sonucu bekleniyor. Birkaç dakika içinde güncellenecek.'
              : 'Başlattığınız ${money(p.amount)} tutarındaki ödemeye dönebilir veya vazgeçip mektubu düzenleyebilirsiniz.',
          style: TextStyle(color: Brand.warnText),
        ),
        const SizedBox(height: 12),
        Row(children: [
          if (p != null)
            Expanded(
              child: FilledButton(onPressed: _busy ? null : () => _resumePayment(p), child: const Text('Ödemeye dön')),
            ),
          if (p != null) const SizedBox(width: 10),
          Expanded(child: OutlinedButton(onPressed: _busy ? null : _abandon, child: const Text('Vazgeç'))),
        ]),
      ]),
    );
  }

  Widget _photos(Letter l, AppSettings s) {
    final client = AppScope.of(context).api.client;
    final canAdd = l.isEditable && l.photos.length < s.maxPhotos;
    if (l.photos.isEmpty && !l.isEditable) return const SizedBox.shrink();
    return SectionCard(
      title: 'Fotoğraflar (${l.photos.length}/${s.maxPhotos})',
      trailing: l.isEditable
          ? Text('Adet: +${money(s.prices.photo)}${s.prices.vat}', style: TextStyle(color: Brand.muted, fontSize: 12))
          : null,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        if (l.photos.isNotEmpty)
          GridView.extent(
            maxCrossAxisExtent: 130,
            padding: EdgeInsets.zero,
            shrinkWrap: true,
            physics: const NeverScrollableScrollPhysics(),
            mainAxisSpacing: 8,
            crossAxisSpacing: 8,
            children: [
              for (final (i, p) in l.photos.indexed)
                Stack(fit: StackFit.expand, children: [
                  // Dokununca tam ekran açılır (kaydırarak diğer fotoğraflar, iki parmakla yakınlaştırma).
                  GestureDetector(
                    onTap: () => showPhotoViewer(context,
                        urls: [for (final x in l.photos) client.absolute(x.url)],
                        titles: [for (final x in l.photos) x.fileName],
                        initialIndex: i,
                        headers: client.authHeaders),
                    child: Semantics(
                      button: true,
                      label: '${p.fileName} fotoğrafını büyüt',
                      child: ClipRRect(
                        borderRadius: BorderRadius.circular(10),
                        child: Image.network(
                          client.absolute(p.url),
                          headers: client.authHeaders,
                          fit: BoxFit.cover,
                          errorBuilder: (_, _, _) =>
                              Container(color: Brand.paper2, child: Icon(Icons.broken_image_outlined, color: Brand.muted)),
                        ),
                      ),
                    ),
                  ),
                  if (l.isEditable)
                    Positioned(
                      top: 4,
                      right: 4,
                      child: Material(
                        color: Colors.black54,
                        shape: const CircleBorder(),
                        child: InkWell(
                          customBorder: const CircleBorder(),
                          onTap: _busy ? null : () => _removePhoto(p),
                          child: const Padding(
                            padding: EdgeInsets.all(4),
                            child: Icon(Icons.close, size: 16, color: Colors.white, semanticLabel: 'Fotoğrafı kaldır'),
                          ),
                        ),
                      ),
                    ),
                ]),
            ],
          ),
        if (l.photos.isEmpty)
          Text('Mektubunuzla birlikte basılacak fotoğraflar ekleyebilirsiniz.', style: TextStyle(color: Brand.muted)),
        if (canAdd) ...[
          const SizedBox(height: 12),
          Row(children: [
            Expanded(
              child: OutlinedButton.icon(
                onPressed: _busy ? null : () => _addPhoto(ImageSource.gallery),
                icon: const Icon(Icons.photo_library_outlined),
                label: const Text('Galeriden'),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: OutlinedButton.icon(
                onPressed: _busy ? null : () => _addPhoto(ImageSource.camera),
                icon: const Icon(Icons.photo_camera_outlined),
                label: const Text('Kamera'),
              ),
            ),
          ]),
        ],
      ]),
    );
  }

  Widget _documents(Letter l, AppSettings s) {
    final canAdd = l.isEditable && l.documents.length < s.maxDocuments;
    return SectionCard(
      title: 'Belgeler (${l.documents.length}/${s.maxDocuments})',
      trailing: l.isEditable
          ? Text('Sayfa: +${money(s.prices.document)}${s.prices.vat}', style: TextStyle(color: Brand.muted, fontSize: 12))
          : null,
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        Text('Dilekçe, vekaletname, okul belgesi gibi evraklar basılıp mektubunuzla aynı zarfa konur.',
            style: TextStyle(color: Brand.muted)),
        for (final d in l.documents)
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: Icon(d.isPdf ? Icons.picture_as_pdf_outlined : Icons.image_outlined, color: Brand.navy),
            title: Text(d.fileName, maxLines: 1, overflow: TextOverflow.ellipsis),
            subtitle: Text(d.isPdf ? 'PDF' : 'Görsel · görmek için dokunun'),
            onTap: d.isPdf ? null : () => _previewDocument(d),
            trailing: l.isEditable
                ? IconButton(
                    tooltip: 'Belgeyi kaldır',
                    icon: const Icon(Icons.delete_outline),
                    onPressed: _busy ? null : () => _removeDocument(d),
                  )
                : null,
          ),
        if (canAdd) ...[
          const SizedBox(height: 12),
          Row(children: [
            Expanded(
              child: OutlinedButton.icon(
                onPressed: _busy ? null : _pickDocumentFile,
                icon: const Icon(Icons.upload_file_outlined),
                label: const Text('Dosya seç'),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: OutlinedButton.icon(
                onPressed: _busy ? null : _scanDocument,
                icon: const Icon(Icons.document_scanner_outlined),
                label: const Text('Fotoğrafını çek'),
              ),
            ),
          ]),
          const SizedBox(height: 4),
          Text('PDF, JPG veya PNG · en fazla ${s.maxDocumentBytes ~/ (1024 * 1024)} MB',
              style: TextStyle(color: Brand.muted, fontSize: 12)),
        ],
      ]),
    );
  }
}

class _LetterPreview extends StatefulWidget {
  const _LetterPreview({required this.letter, required this.settings});
  final Letter letter;
  final AppSettings settings;

  @override
  State<_LetterPreview> createState() => _LetterPreviewState();
}

class _LetterPreviewState extends State<_LetterPreview> {
  /// Uzun mektup kısaltılmış açılır; altındaki özet ve ödeme bilgileri aşağıda kalmasın.
  static const _collapsedLines = 12;
  bool _expanded = false;

  @override
  Widget build(BuildContext context) {
    final l = widget.letter;
    final settings = widget.settings;
    final long = l.content.length > 500 || '\n'.allMatches(l.content).length >= _collapsedLines;
    final maxLines = long && !_expanded ? _collapsedLines : null;
    final style = LetterLook.textStyle(l.font, l.ink, l.textSize);
    final extras = [
      '${settings.label(settings.paperColors, l.paper)} kâğıt',
      '${settings.label(settings.envelopeColors, l.envelope)} zarf',
      settings.label(settings.fonts, l.font),
      '${settings.label(settings.textSizes, l.textSize)} yazı',
      if (l.scent != null) '${l.scent!.name} kokulu',
      if (l.postcards.isNotEmpty)
        '${l.postcards.length > 1 ? 'Kartpostallar' : 'Kartpostal'}: ${l.postcards.map((p) => p.title).join(', ')}',
      if (l.withCalendar) 'Takvim',
      '${l.pageCount} sayfa',
    ];
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      Container(
        constraints: const BoxConstraints(minHeight: 180),
        padding: const EdgeInsets.all(20),
        decoration: BoxDecoration(
          color: LetterLook.paperColor(l.paper),
          borderRadius: BorderRadius.circular(6),
          border: Border.all(color: Brand.line),
          boxShadow: const [BoxShadow(color: Color(0x14000000), blurRadius: 12, offset: Offset(0, 4))],
        ),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (l.contentFormatted != null && l.content.isNotEmpty)
            RichLetterText(html: l.contentFormatted!, style: style, maxLines: maxLines)
          else
            Text(l.content.isEmpty ? 'Mektup metni henüz yazılmadı.' : l.content,
                maxLines: maxLines,
                overflow: maxLines == null ? null : TextOverflow.ellipsis,
                style: l.content.isEmpty ? style.copyWith(color: Brand.muted) : style),
        ]),
      ),
      if (long)
        TextButton.icon(
          onPressed: () => setState(() => _expanded = !_expanded),
          icon: Icon(_expanded ? Icons.expand_less : Icons.expand_more),
          label: Text(_expanded ? 'Mektubu kısalt' : 'Mektubun tamamını göster'),
        ),
      const SizedBox(height: 8),
      Wrap(spacing: 6, runSpacing: 6, children: [
        for (final e in extras)
          Container(
            padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
            decoration: BoxDecoration(color: Brand.paper2, borderRadius: BorderRadius.circular(8)),
            child: Text(e, style: TextStyle(fontSize: 12, color: Brand.muted)),
          ),
        for (final p in l.postcards)
          if (p.imageUrl != null) PostcardTile(imageUrl: AppScope.read(context).api.client.absolute(p.imageUrl!), width: 42),
      ]),
    ]);
  }
}

class _ReviewCard extends StatefulWidget {
  const _ReviewCard({required this.letter, required this.onSubmitted});
  final Letter letter;
  final void Function(Letter) onSubmitted;

  @override
  State<_ReviewCard> createState() => _ReviewCardState();
}

class _ReviewCardState extends State<_ReviewCard> {
  final _comment = TextEditingController();
  int _rating = 0;
  bool _busy = false;

  @override
  void dispose() {
    _comment.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_rating == 0) {
      showMessage(context, 'Lütfen 1-5 arası puan verin.', error: true);
      return;
    }
    if (_comment.text.trim().length < 10) {
      showMessage(context, 'Yorumunuz en az 10 karakter olmalıdır.', error: true);
      return;
    }
    setState(() => _busy = true);
    try {
      final l = await AppScope.read(context).api.review(widget.letter.id, _rating, _comment.text.trim());
      widget.onSubmitted(l);
      if (mounted) showMessage(context, 'Teşekkürler! Yorumunuz onaylandıktan sonra yayınlanacak. 💌');
    } catch (e) {
      if (mounted) showMessage(context, errorText(e), error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final r = widget.letter.review;
    final reward = AppScope.of(context).settings?.reviewReward ?? 0;
    if (r != null) {
      return SectionCard(
        title: 'Yorumunuz',
        trailing: Text(r.statusLabel, style: TextStyle(color: Brand.muted, fontSize: 12)),
        child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Stars(rating: r.rating.toDouble()),
          if (r.comment.isNotEmpty) ...[const SizedBox(height: 6), Text(r.comment)],
          if (r.rejectionReason != null)
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Text('Yayınlanmadı: ${r.rejectionReason}', style: TextStyle(color: Theme.of(context).colorScheme.error)),
            ),
        ]),
      );
    }
    return SectionCard(
      title: 'Mektubunuz ulaştı, deneyiminizi puanlayın',
      child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
        if (reward > 0)
          Container(
            margin: const EdgeInsets.only(bottom: 8),
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            decoration: BoxDecoration(color: Brand.success.withValues(alpha: 0.12), borderRadius: BorderRadius.circular(8)),
            child: Text('🎁 Yorumunuz onaylanınca ${number(reward)} MektupPuan kazanırsınız.',
                style: TextStyle(color: Brand.success, fontSize: 13)),
          ),
        FittedBox(
          fit: BoxFit.scaleDown,
          child: Row(children: [
            for (var i = 1; i <= 5; i++)
              IconButton(
                tooltip: '$i yıldız',
                iconSize: 36,
                onPressed: () => setState(() => _rating = i),
                icon: Icon(_rating >= i ? Icons.star_rounded : Icons.star_outline_rounded, color: const Color(0xFFE0A100)),
              ),
          ]),
        ),
        TextField(
          controller: _comment,
          minLines: 2,
          maxLines: 5,
          maxLength: 1000,
          textCapitalization: TextCapitalization.sentences,
          decoration: const InputDecoration(hintText: 'Deneyiminizi birkaç cümleyle anlatın'),
        ),
        const SizedBox(height: 8),
        FilledButton(onPressed: _busy ? null : _submit, child: const Text('Yorumu gönder')),
      ]),
    );
  }
}
