import 'package:flutter/material.dart';
import 'package:google_fonts/google_fonts.dart';

import '../api/models.dart';
import 'theme.dart';

/// Mektup önizlemesindeki renkler ve yazı stilleri (sitedeki site.css ile aynı).
class LetterLook {
  static const paper = {
    'White': Color(0xFFFFFFFF),
    'Cream': Color(0xFFFBF3DF),
    'Pink': Color(0xFFFDE4EA),
    'Blue': Color(0xFFE3EEFB),
    'Green': Color(0xFFE5F4E3),
  };

  static const envelope = {
    'White': Color(0xFFFFFFFF),
    'Kraft': Color(0xFFC8A27A),
    'Red': Color(0xFFB3263A),
    'Navy': Color(0xFF26304E),
    'Pink': Color(0xFFF4B6C6),
  };

  static const ink = {
    'Black': Color(0xFF222222),
    'Navy': Color(0xFF1F3A68),
    'Burgundy': Color(0xFF7A1F33),
  };

  /// Yönetim → Renkler'den gelen renk (ayarlar okunduysa), yoksa yerleşik varsayılan.
  static Color paperColor(String v) => _color(LetterPalette.paper(v)) ?? paper[v] ?? Colors.white;
  static Color envelopeColor(String v) => _color(LetterPalette.envelope(v)) ?? envelope[v] ?? Colors.white;
  static Color? _color(int? argb) => argb == null ? null : Color(argb);

  /// Koyu zarf: üstündeki yazı beyaz (sitedeki env-dark ile aynı eşik).
  static bool isDarkEnvelope(String v) => envelopeColor(v).computeLuminance() < 0.18;
  static Color inkColor(String v) => ink[v] ?? const Color(0xFF222222);

  /// Yazı boyutu çarpanı (sitedeki .tsize-* ile aynı): Küçük %85, Orta %100, Büyük %120.
  static double sizeScale(String size) => switch (size) {
        'Small' => 0.85,
        'Large' => 1.2,
        _ => 1.0,
      };

  static TextStyle textStyle(String font, String inkName, [String size = 'Medium']) {
    final color = inkColor(inkName);
    final k = sizeScale(size);
    return switch (font) {
      // Sistem el yazısı fontu: Android "cursive" (Dancing Script), iOS Snell Roundhand.
      // Yapay italik kullanılmaz; bazı cihazlarda "ı" harfi yanlış çiziliyor.
      'Handwriting' => TextStyle(
          color: color, fontSize: 21 * k, height: 1.45, fontFamily: 'cursive', fontFamilyFallback: const ['Snell Roundhand', 'Segoe Script']),
      'Sans' => TextStyle(color: color, fontSize: 15 * k, height: 1.6),
      // Zarif (Kurale) ve Süslü (Berkshire Swash): sitedeki Google yazı tipleri; ilk kullanımda indirilip önbelleğe alınır.
      'Elegant' => _web(GoogleFonts.kurale, TextStyle(color: color, fontSize: 16 * k, height: 1.6),
          const ['Georgia', 'Times New Roman'], 'serif'),
      'Ornate' => _web(GoogleFonts.berkshireSwash, TextStyle(color: color, fontSize: 16 * k, height: 1.6),
          const ['Snell Roundhand', 'Segoe Script'], 'cursive'),
      _ => TextStyle(color: color, fontSize: 16 * k, height: 1.6, fontFamily: 'serif', fontFamilyFallback: const ['Georgia', 'Times New Roman']),
    };
  }

  /// Google yazı tipi (testlerde ağ olmadığından [Brand.webFonts] kapalıyken sistem yazısı kullanılır).
  static TextStyle _web(TextStyle Function({TextStyle? textStyle}) font, TextStyle base, List<String> fallback, String family) =>
      Brand.webFonts
          ? font(textStyle: base).copyWith(fontFamilyFallback: fallback)
          : base.copyWith(fontFamily: family, fontFamilyFallback: fallback);
}

/// Sitede biçimlendirilmiş mektup metni (kalın / italik / altı çizili / mürekkep rengi).
/// Sunucu yalnızca <b>, <i>, <u>, <span class="rt-ink-…"> ve "\n" içeren temizlenmiş bir biçim gönderir.
class RichLetterText extends StatelessWidget {
  const RichLetterText({super.key, required this.html, required this.style, this.maxLines});
  final String html;
  final TextStyle style;

  /// Verilirse metin bu satırda kısaltılır.
  final int? maxLines;

  static final _tag = RegExp(r'<(/?)(b|i|u|span)(?:\s+class="rt-ink-(\w+)")?>');

  static String _decode(String s) => s
      .replaceAllMapped(RegExp(r'&#(\d+);'), (m) => String.fromCharCode(int.parse(m[1]!)))
      .replaceAll('&lt;', '<')
      .replaceAll('&gt;', '>')
      .replaceAll('&quot;', '"')
      .replaceAll('&amp;', '&');

  static List<TextSpan> spans(String html) {
    final out = <TextSpan>[];
    var bold = 0, italic = 0, underline = 0;
    final inks = <String>[];
    var pos = 0;
    void add(String raw) {
      if (raw.isEmpty) return;
      out.add(TextSpan(
        text: _decode(raw),
        style: TextStyle(
          fontWeight: bold > 0 ? FontWeight.bold : null,
          fontStyle: italic > 0 ? FontStyle.italic : null,
          decoration: underline > 0 ? TextDecoration.underline : null,
          color: inks.isNotEmpty ? LetterLook.inkColor(inks.last) : null,
        ),
      ));
    }

    for (final m in _tag.allMatches(html)) {
      add(html.substring(pos, m.start));
      pos = m.end;
      final close = m[1] == '/';
      final d = close ? -1 : 1;
      switch (m[2]) {
        case 'b':
          bold = (bold + d).clamp(0, 99);
        case 'i':
          italic = (italic + d).clamp(0, 99);
        case 'u':
          underline = (underline + d).clamp(0, 99);
        case 'span':
          if (close) {
            if (inks.isNotEmpty) inks.removeLast();
          } else {
            inks.add(m[3] ?? 'Black');
          }
      }
    }
    add(html.substring(pos));
    return out;
  }

  @override
  Widget build(BuildContext context) => Text.rich(TextSpan(style: style, children: spans(html)),
      maxLines: maxLines, overflow: maxLines == null ? null : TextOverflow.ellipsis);
}

/// Küçük renk örneği (seçim çiplerinde).
class Swatch extends StatelessWidget {
  const Swatch(this.color, {super.key, this.size = 18});
  final Color color;
  final double size;

  @override
  Widget build(BuildContext context) => Container(
        width: size,
        height: size,
        decoration: BoxDecoration(
          color: color,
          shape: BoxShape.circle,
          border: Border.all(color: Colors.black.withValues(alpha: 0.15)),
        ),
      );
}

/// Kartpostal görseli (yönetim panelinden yüklenen ön yüz, 3:2). [imageUrl] tam adres olmalı; yoksa (eski siparişler) simge gösterilir.
class PostcardTile extends StatelessWidget {
  const PostcardTile({super.key, required this.imageUrl, this.selected = false, this.width = 96});
  final String? imageUrl;
  final bool selected;
  final double width;

  @override
  Widget build(BuildContext context) {
    final placeholder = Container(
      color: const Color(0xFFF3F1EA),
      alignment: Alignment.center,
      child: Icon(Icons.image_outlined, color: Colors.black.withValues(alpha: 0.3), size: width * 0.3),
    );
    return AnimatedContainer(
      duration: const Duration(milliseconds: 150),
      width: width,
      height: width * 2 / 3,
      decoration: BoxDecoration(
        borderRadius: BorderRadius.circular(10),
        border: Border.all(
            color: selected ? Theme.of(context).colorScheme.primary : Colors.black.withValues(alpha: 0.1),
            width: selected ? 3 : 1),
        boxShadow: const [BoxShadow(color: Color(0x1A000000), blurRadius: 4, offset: Offset(0, 2))],
      ),
      clipBehavior: Clip.antiAlias,
      child: imageUrl == null
          ? placeholder
          : Image.network(imageUrl!, fit: BoxFit.cover, errorBuilder: (_, _, _) => placeholder),
    );
  }
}
