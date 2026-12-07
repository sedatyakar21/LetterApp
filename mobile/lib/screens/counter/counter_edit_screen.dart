import 'dart:async';

import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';

import '../../api/api_client.dart';
import '../../ui/common.dart';
import '../../ui/theme.dart';
import 'counter_screen.dart';
import 'counter_settings.dart';

/// Düzenleme ekranının sonucu: yeni ayarlar ya da "sayacı sil".
class CounterEditResult {
  const CounterEditResult.saved(CounterSettings this.settings) : deleted = false;
  const CounterEditResult.deleted()
      : settings = null,
        deleted = true;
  final CounterSettings? settings;
  final bool deleted;
}

/// Sayaç oluşturma / düzenleme: tür (geçen / kalan), tarih ve saat, yazılar, emojiler, galeriden arka plan.
class CounterEditScreen extends StatefulWidget {
  const CounterEditScreen({super.key, required this.store, this.initial});
  final CounterStore store;
  final CounterSettings? initial;

  @override
  State<CounterEditScreen> createState() => _CounterEditScreenState();
}

class _CounterEditScreenState extends State<CounterEditScreen> {
  late CounterSettings _s;
  late final _top = TextEditingController(text: _s.topText);
  late final _bottom = TextEditingController(text: _s.bottomText);
  late final _topEmoji = TextEditingController(text: _s.topEmoji);
  late final _bottomEmoji = TextEditingController(text: _s.bottomEmoji);
  bool _saved = false;
  bool _picking = false;
  bool _busy = false;
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    final now = DateTime.now();
    _s = widget.initial ?? CounterSettings(date: DateTime(now.year, now.month, now.day).subtract(const Duration(days: 30)));
    // Önizlemedeki saniye canlı aksın.
    _timer = Timer.periodic(const Duration(seconds: 1), (_) {
      if (mounted) setState(() {});
    });
  }

  @override
  void dispose() {
    _timer?.cancel();
    // Kaydedilmeden çıkıldıysa bu ekranda seçilen (artık kullanılmayacak) görsel silinir.
    if (!_saved && _s.imagePath != widget.initial?.imagePath) widget.store.deleteImage(_s.imagePath);
    _top.dispose();
    _bottom.dispose();
    _topEmoji.dispose();
    _bottomEmoji.dispose();
    super.dispose();
  }

  CounterSettings get _current => _s.copyWith(
        topText: _top.text.trim(),
        bottomText: _bottom.text.trim(),
        topEmoji: _topEmoji.text.trim(),
        bottomEmoji: _bottomEmoji.text.trim(),
      );

  void _setMode(CounterMode mode) {
    // Yazılar değiştirilmemişse yeni türün hazır yazılarına geçilir.
    final since = mode == CounterMode.since;
    String swap(String text, String sinceDefault, String untilDefault) =>
        text == sinceDefault || text == untilDefault ? (since ? sinceDefault : untilDefault) : text;
    _top.text = swap(_top.text.trim(), CounterSettings.defaultSinceTop, CounterSettings.defaultUntilTop);
    _bottom.text = swap(_bottom.text.trim(), CounterSettings.defaultSinceBottom, CounterSettings.defaultUntilBottom);
    if (_bottomEmoji.text.trim() == (since ? '⏳' : '😔')) _bottomEmoji.text = since ? '😔' : '⏳';
    setState(() => _s = _s.copyWith(mode: mode));
  }

  Future<void> _pickDate() async {
    FocusManager.instance.primaryFocus?.unfocus(); // takvim kapanınca klavye yeniden açılmasın
    final picked = await showDatePicker(
      context: context,
      initialDate: _s.date,
      firstDate: DateTime(1950),
      lastDate: DateTime(2100),
      helpText: _s.mode == CounterMode.since ? 'Başlangıç tarihi' : 'Hedef tarih',
    );
    if (picked == null) return;
    setState(() => _s = _s.copyWith(date: DateTime(picked.year, picked.month, picked.day, _s.date.hour, _s.date.minute)));
  }

  Future<void> _pickTime() async {
    final picked = await showTimePicker(
      context: context,
      initialTime: TimeOfDay.fromDateTime(_s.date),
      helpText: 'Saat',
      builder: (c, child) => MediaQuery(data: MediaQuery.of(c).copyWith(alwaysUse24HourFormat: true), child: child!),
    );
    if (picked == null) return;
    final d = _s.date;
    setState(() => _s = _s.copyWith(date: DateTime(d.year, d.month, d.day, picked.hour, picked.minute)));
  }

  Future<void> _pickImage() async {
    setState(() => _picking = true);
    try {
      final file = await ImagePicker().pickImage(source: ImageSource.gallery, maxWidth: 2000, maxHeight: 2000, imageQuality: 88);
      if (file == null) return;
      final kept = await widget.store.keepImage(file.path);
      // Bu ekranda daha önce seçilmiş (henüz kaydedilmemiş) görsel artık kullanılmaz.
      if (_s.imagePath != widget.initial?.imagePath) await widget.store.deleteImage(_s.imagePath);
      if (mounted) setState(() => _s = _s.copyWith(imagePath: kept));
    } catch (_) {
      if (mounted) showMessage(context, 'Fotoğraf seçilemedi. Galeri izni verildiğinden emin olun.', error: true);
    } finally {
      if (mounted) setState(() => _picking = false);
    }
  }

  void _removeImage() {
    if (_s.imagePath != widget.initial?.imagePath) widget.store.deleteImage(_s.imagePath);
    setState(() => _s = _s.copyWith(clearImage: true));
  }

  /// Hesaba kaydeder (fotoğraf yeni seçildiyse yüklenir); başarılıysa ekran kapanır.
  Future<void> _save() async {
    final s = _current;
    if (s.topText.isEmpty && s.bottomText.isEmpty && s.topEmoji.isEmpty && s.bottomEmoji.isEmpty) {
      showMessage(context, 'Sayaca en az bir yazı veya emoji ekleyin.', error: true);
      return;
    }
    setState(() => _busy = true);
    try {
      final saved = await widget.store.save(s, widget.initial);
      _saved = true;
      if (mounted) Navigator.of(context).pop(CounterEditResult.saved(saved));
    } on ApiException catch (e) {
      if (mounted) showMessage(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _delete() async {
    if (!await confirm(context,
        title: 'Sayaç silinsin mi?',
        message: 'Sayaç ve arka plan fotoğrafı hesabınızdan silinir; web sitesinde de görünmez.',
        ok: 'Sil',
        danger: true)) {
      return;
    }
    if (!mounted) return;
    setState(() => _busy = true);
    try {
      await widget.store.delete();
      // Bu ekranda seçilen yeni görsel dispose'da temizlenir.
      if (mounted) Navigator.of(context).pop(const CounterEditResult.deleted());
    } on ApiException catch (e) {
      if (mounted) showMessage(context, e.message, error: true);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = _current;
    final now = DateTime.now();
    final warn = s.mode == CounterMode.since
        ? (s.date.isAfter(now) ? 'Seçtiğiniz tarih henüz gelmedi; sayaç o ana kadar 0 gösterir. "Kalan süre"yi mi seçmek istersiniz?' : null)
        : (s.date.isBefore(now) ? 'Seçtiğiniz tarih geçmişte; sayaç "Gün geldi!" gösterir. "Geçen süre"yi mi seçmek istersiniz?' : null);

    return Scaffold(
      appBar: SiteAppBar(title: Text(widget.initial == null ? 'Sayaç oluştur' : 'Sayacı düzenle')),
      body: ListView(padding: const EdgeInsets.all(16), children: [
        // Canlı önizleme
        ClipRRect(
          borderRadius: BorderRadius.circular(16),
          // Ana sayfadaki kartla aynı yükseklik kuralı: resim kırpılmadan görünür.
          child: CounterCardBox(
            imagePath: s.imagePath,
            minHeight: 240,
            child: Stack(alignment: Alignment.center, children: [
              if (s.imagePath case final path?)
                Positioned.fill(child: CounterPhoto(path: path))
              else
                const Positioned.fill(child: DecoratedBox(decoration: BoxDecoration(gradient: Brand.gradient))),
              if (s.imagePath != null) const Positioned.fill(child: ColoredBox(color: Color(0x66000000))),
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 8),
                child: FittedBox(fit: BoxFit.scaleDown, child: CounterFace(settings: s, now: now, scale: 0.6)),
              ),
            ]),
          ),
        ),
        const SizedBox(height: 16),
        SegmentedButton<CounterMode>(
          showSelectedIcon: false,
          segments: const [
            ButtonSegment(value: CounterMode.since, icon: Icon(Icons.history), label: Text('Geçen süre')),
            ButtonSegment(value: CounterMode.until, icon: Icon(Icons.hourglass_bottom), label: Text('Kalan süre')),
          ],
          selected: {s.mode},
          onSelectionChanged: (v) => _setMode(v.first),
        ),
        const SizedBox(height: 6),
        Text(
          s.mode == CounterMode.since
              ? 'Ayrılık gününden bu yana geçen süreyi sayar (ör. "Sensiz 120 gün geçti").'
              : 'Kavuşacağınız güne kalan süreyi sayar (ör. "Kavuşmamıza 45 gün kaldı").',
          style: TextStyle(color: Brand.muted, fontSize: 12),
        ),
        const SizedBox(height: 12),
        Card(
          child: Column(children: [
            ListTile(
              leading: Icon(Icons.event, color: Brand.navy),
              title: Text(s.mode == CounterMode.since ? 'Başlangıç tarihi' : 'Hedef tarih'),
              subtitle: Text(dateText(s.date)),
              trailing: const Icon(Icons.edit_calendar_outlined),
              onTap: _pickDate,
            ),
            const Divider(height: 1, indent: 16, endIndent: 16),
            ListTile(
              leading: Icon(Icons.schedule, color: Brand.navy),
              title: const Text('Saat'),
              subtitle: Text('${s.date.hour.toString().padLeft(2, '0')}:${s.date.minute.toString().padLeft(2, '0')}'),
              trailing: const Icon(Icons.edit_outlined),
              onTap: _pickTime,
            ),
          ]),
        ),
        if (warn != null) ...[
          const SizedBox(height: 8),
          Text(warn, style: TextStyle(color: Brand.warnText, fontSize: 12)),
        ],
        const SizedBox(height: 16),
        _textRow(_topEmoji, _top, 'Üst yazı', 'ör. Sensiz'),
        const SizedBox(height: 12),
        _textRow(_bottomEmoji, _bottom, 'Alt yazı', 'ör. Geçti'),
        const SizedBox(height: 16),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(12),
            child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
              Row(children: [
                Icon(Icons.image_outlined, color: Brand.navy),
                const SizedBox(width: 12),
                const Expanded(child: Text('Arka plan', style: TextStyle(fontWeight: FontWeight.w600, fontSize: 16))),
              ]),
              const SizedBox(height: 4),
              Text(s.imagePath == null ? 'Şu an BiMektubum renkleri kullanılıyor.' : 'Galeriden seçtiğiniz fotoğraf kullanılıyor.',
                  style: TextStyle(color: Brand.muted, fontSize: 12)),
              const SizedBox(height: 10),
              Row(children: [
                Expanded(
                  child: FilledButton.tonalIcon(
                    onPressed: _picking ? null : _pickImage,
                    icon: _picking
                        ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
                        : const Icon(Icons.photo_library_outlined),
                    label: Text(s.imagePath == null ? 'Galeriden seç' : 'Değiştir'),
                  ),
                ),
                if (s.imagePath != null) ...[
                  const SizedBox(width: 8),
                  OutlinedButton.icon(onPressed: _removeImage, icon: const Icon(Icons.close), label: const Text('Kaldır')),
                ],
              ]),
            ]),
          ),
        ),
        const SizedBox(height: 20),
        FilledButton.icon(
          onPressed: _busy || _picking ? null : _save,
          icon: _busy
              ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2))
              : const Icon(Icons.check),
          label: Text(_busy ? 'Kaydediliyor…' : 'Kaydet'),
        ),
        if (widget.initial != null) ...[
          const SizedBox(height: 8),
          TextButton(
            style: TextButton.styleFrom(foregroundColor: Theme.of(context).colorScheme.error),
            onPressed: _busy ? null : _delete,
            child: const Text('Sayacı sil'),
          ),
        ],
        const SizedBox(height: 8),
        Text('Sayaç hesabınıza kaydedilir; bimektubum.com/sayac adresinde de görünür. Fotoğrafınız yalnızca size gösterilir.',
            textAlign: TextAlign.center, style: TextStyle(color: Brand.muted, fontSize: 12)),
      ]),
    );
  }

  Widget _textRow(TextEditingController emoji, TextEditingController text, String label, String hint) => Row(children: [
        SizedBox(
          width: 76,
          child: TextField(
            controller: emoji,
            textAlign: TextAlign.center,
            maxLength: 8,
            style: const TextStyle(fontSize: 22),
            decoration: const InputDecoration(labelText: 'Emoji', counterText: ''),
            onChanged: (_) => setState(() {}),
          ),
        ),
        const SizedBox(width: 8),
        Expanded(
          child: TextField(
            controller: text,
            maxLength: 30,
            textCapitalization: TextCapitalization.sentences,
            decoration: InputDecoration(labelText: label, hintText: hint, counterText: ''),
            onChanged: (_) => setState(() {}),
          ),
        ),
      ]);
}
