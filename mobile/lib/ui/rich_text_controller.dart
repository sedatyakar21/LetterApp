import 'package:flutter/material.dart';

import 'letter_style.dart';

/// Biçim türleri (web editöründeki B / I / U butonları).
enum RichAttr { bold, italic, underline }

/// Bir harfin biçimi: kalın / italik / altı çizili ve (sitede verilmiş olabilen) mürekkep rengi.
@immutable
class RichFormat {
  const RichFormat({this.bold = false, this.italic = false, this.underline = false, this.ink});
  final bool bold, italic, underline;

  /// Harfe özel mürekkep (sitede seçili metne verilir); null: mektubun genel mürekkebi.
  final String? ink;

  static const plain = RichFormat();

  bool get isPlain => !bold && !italic && !underline && ink == null;

  bool has(RichAttr a) => switch (a) { RichAttr.bold => bold, RichAttr.italic => italic, RichAttr.underline => underline };

  RichFormat withAttr(RichAttr a, bool on) => RichFormat(
        bold: a == RichAttr.bold ? on : bold,
        italic: a == RichAttr.italic ? on : italic,
        underline: a == RichAttr.underline ? on : underline,
        ink: ink,
      );

  TextStyle style({bool composing = false}) => TextStyle(
        fontWeight: bold ? FontWeight.w700 : null,
        fontStyle: italic ? FontStyle.italic : null,
        decoration: underline || composing ? TextDecoration.underline : null,
        color: ink == null ? null : LetterLook.inkColor(ink!),
      );

  @override
  bool operator ==(Object other) =>
      other is RichFormat && other.bold == bold && other.italic == italic && other.underline == underline && other.ink == ink;

  @override
  int get hashCode => Object.hash(bold, italic, underline, ink);
}

/// Biçimli mektup metni düzenleyicisi. Her harfin biçimi ayrı tutulur ve her düzenlemede metinle birlikte kaydırılır.
/// Sunucuya web editörüyle aynı dar HTML gönderilir: yalnızca &lt;b&gt;, &lt;i&gt;, &lt;u&gt;, &lt;span class="rt-ink-…"&gt;
/// ve "\n" (sunucu yine de temizler; bkz. LetterRichText).
class RichTextController extends TextEditingController {
  RichTextController._(String text, this._formats) : super(text: text);

  /// [html] (sunucudaki biçimli metin) verilir ve düz metni [text] ile aynıysa biçimiyle açılır; değilse düz metin.
  factory RichTextController.fromContent(String text, {String? html}) {
    if (html != null) {
      final parsed = parse(html);
      if (parsed.text == text) return RichTextController._(parsed.text, parsed.formats);
    }
    return RichTextController._(text, List.filled(text.length, RichFormat.plain, growable: true));
  }

  List<RichFormat> _formats;

  /// İmleç bir noktadayken basılan B / I / U: o noktadan yazılacak metnin biçimi (imleç başka yere gidince unutulur).
  RichFormat? _typing;

  @override
  set value(TextEditingValue v) {
    final old = super.value;
    if (v.text != old.text) {
      _applyEdit(old.text, v.text);
    } else if (v.selection != old.selection) {
      _typing = null;
    }
    super.value = v;
  }

  /// Eski ve yeni metnin ortak başı / sonu dışındaki kısım değişmiştir: silinen harflerin biçimi atılır,
  /// eklenenler önceki harfin (ya da basılmış B / I / U'nun) biçimini alır.
  void _applyEdit(String before, String after) {
    final min = before.length < after.length ? before.length : after.length;
    var p = 0;
    while (p < min && before.codeUnitAt(p) == after.codeUnitAt(p)) {
      p++;
    }
    var s = 0;
    while (s < min - p && before.codeUnitAt(before.length - 1 - s) == after.codeUnitAt(after.length - 1 - s)) {
      s++;
    }
    final removed = before.length - p - s;
    final inserted = after.length - p - s;
    if (_formats.length != before.length) {
      // Beklenmeyen durum (biçim listesi metinden kopmuş): biçim korunamaz, düz metne dönülür.
      _formats = List.filled(after.length, RichFormat.plain, growable: true);
      return;
    }
    final format = _typing ?? (removed > 0 ? _formats[p] : (p > 0 ? _formats[p - 1] : (s > 0 ? _formats[p] : RichFormat.plain)));
    _formats.replaceRange(p, p + removed, List.filled(inserted, format));
  }

  RichFormat get _caretFormat {
    final o = selection.baseOffset;
    if (_formats.isEmpty || o < 0) return RichFormat.plain;
    return o > 0 ? _formats[o - 1] : _formats[0];
  }

  (int, int)? get _range {
    if (!selection.isValid || selection.isCollapsed) return null;
    return (selection.start, selection.end);
  }

  /// Araç çubuğunda butonun basılı görünmesi: seçimin tamamı (ya da imleçteki yazım biçimi) bu biçimde mi.
  bool isActive(RichAttr a) {
    final r = _range;
    if (r == null) return (_typing ?? _caretFormat).has(a);
    for (var i = r.$1; i < r.$2; i++) {
      if (!_formats[i].has(a)) return false;
    }
    return true;
  }

  /// B / I / U: seçili metne uygular (tamamı zaten öyleyse kaldırır); seçim yoksa bundan sonra yazılacak metne.
  void toggle(RichAttr a) {
    final r = _range;
    if (r == null) {
      if (!selection.isValid) return;
      final base = _typing ?? _caretFormat;
      _typing = base.withAttr(a, !base.has(a));
    } else {
      final on = !isActive(a);
      for (var i = r.$1; i < r.$2; i++) {
        _formats[i] = _formats[i].withAttr(a, on);
      }
    }
    notifyListeners();
  }

  /// Biçimi temizle (web'deki Tx): seçili metnin tüm biçimi (renk dahil) kalkar; seçim yoksa düz yazmaya geçilir.
  void clearFormatting() {
    final r = _range;
    if (r == null) {
      _typing = RichFormat.plain;
    } else {
      for (var i = r.$1; i < r.$2; i++) {
        _formats[i] = RichFormat.plain;
      }
    }
    notifyListeners();
  }

  bool get hasFormatting => _formats.any((f) => !f.isPlain);

  /// Seçili metnin bir kısmı biçimli mi (seçim menüsünde "Biçimi temizle" gösterilsin mi).
  bool get selectionHasFormatting {
    final r = _range;
    if (r == null || _formats.length != text.length) return false;
    for (var i = r.$1; i < r.$2; i++) {
      if (!_formats[i].isPlain) return true;
    }
    return false;
  }

  /// Aynı biçimdeki ardışık harfler: (metin, biçim).
  Iterable<(String, RichFormat)> _runs(String text, List<RichFormat> formats) sync* {
    var start = 0;
    for (var i = 1; i <= text.length; i++) {
      if (i == text.length || formats[i] != formats[start]) {
        yield (text.substring(start, i), formats[start]);
        start = i;
      }
    }
  }

  /// Sunucuya gidecek biçimli metin (sunucudaki LetterRichText ile aynı sıra ve kodlama).
  String toHtml() {
    if (_formats.length != text.length) return _encode(text);
    final out = StringBuffer();
    for (final (t, f) in _runs(text, _formats)) {
      if (f.bold) out.write('<b>');
      if (f.italic) out.write('<i>');
      if (f.underline) out.write('<u>');
      if (f.ink != null) out.write('<span class="rt-ink-${f.ink}">');
      out.write(_encode(t));
      if (f.ink != null) out.write('</span>');
      if (f.underline) out.write('</u>');
      if (f.italic) out.write('</i>');
      if (f.bold) out.write('</b>');
    }
    return out.toString();
  }

  static String _encode(String s) =>
      s.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;').replaceAll('"', '&quot;');

  static String _decode(String s) => s
      .replaceAllMapped(RegExp(r'&#(\d+);'), (m) => String.fromCharCode(int.parse(m[1]!)))
      .replaceAll('&lt;', '<')
      .replaceAll('&gt;', '>')
      .replaceAll('&quot;', '"')
      .replaceAll('&amp;', '&');

  static final _tag = RegExp(r'<(/?)(b|i|u|span)(?:\s+class="rt-ink-(\w+)")?>');

  /// Sunucunun gönderdiği biçimli metni harf harf çözer.
  static ({String text, List<RichFormat> formats}) parse(String html) {
    final text = StringBuffer();
    final formats = <RichFormat>[];
    var bold = 0, italic = 0, underline = 0;
    final inks = <String>[];
    var pos = 0;
    void add(String raw) {
      if (raw.isEmpty) return;
      final t = _decode(raw);
      text.write(t);
      final f = RichFormat(bold: bold > 0, italic: italic > 0, underline: underline > 0, ink: inks.isEmpty ? null : inks.last);
      formats.addAll(List.filled(t.length, f));
    }

    for (final m in _tag.allMatches(html)) {
      add(html.substring(pos, m.start));
      pos = m.end;
      final d = m[1] == '/' ? -1 : 1;
      switch (m[2]) {
        case 'b':
          bold = (bold + d).clamp(0, 99);
        case 'i':
          italic = (italic + d).clamp(0, 99);
        case 'u':
          underline = (underline + d).clamp(0, 99);
        case 'span':
          if (d < 0) {
            if (inks.isNotEmpty) inks.removeLast();
          } else {
            inks.add(m[3] ?? 'Black');
          }
      }
    }
    add(html.substring(pos));
    return (text: text.toString(), formats: formats);
  }

  /// Alandaki metin, her parça kendi biçimiyle çizilir (klavyenin henüz onaylanmamış sözcüğü altı çizili).
  @override
  TextSpan buildTextSpan({required BuildContext context, TextStyle? style, required bool withComposing}) {
    final t = text;
    if (_formats.length != t.length || t.isEmpty) {
      return super.buildTextSpan(context: context, style: style, withComposing: withComposing);
    }
    final composing = withComposing && value.isComposingRangeValid ? value.composing : TextRange.empty;
    final children = <TextSpan>[];
    var start = 0;
    bool inComposing(int i) => composing.isValid && i >= composing.start && i < composing.end;
    for (var i = 1; i <= t.length; i++) {
      if (i == t.length || _formats[i] != _formats[start] || inComposing(i) != inComposing(start)) {
        children.add(TextSpan(text: t.substring(start, i), style: _formats[start].style(composing: inComposing(start))));
        start = i;
      }
    }
    return TextSpan(style: style, children: children);
  }
}
