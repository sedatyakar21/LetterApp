import 'package:flutter/material.dart';
import 'package:intl/intl.dart' hide TextDirection;

import '../api/api_client.dart';
import 'theme.dart';

final _money = NumberFormat.currency(locale: 'tr_TR', symbol: '₺', decimalDigits: 2);
final _number = NumberFormat('#,##0.##', 'tr_TR');

String money(double v) => _money.format(v);
String number(double v) => _number.format(v);
String dateText(DateTime d) => DateFormat('d MMMM yyyy', 'tr_TR').format(d);
String dateTimeText(DateTime d) => DateFormat('d MMM yyyy HH:mm', 'tr_TR').format(d);

String errorText(Object e) => e is ApiException ? e.message : 'Beklenmeyen bir hata oluştu.';

void showMessage(BuildContext context, String text, {bool error = false}) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(
      content: Text(text),
      backgroundColor: error ? const Color(0xFFB3261E) : Brand.navyBase,
    ));
}

/// Onay penceresi. [cancel] düğmesi işlemi yapmadan kapatır; onay düğmesi "Vazgeç" gibi bir şey söylüyorsa
/// iki düğme aynı görünmesin diye [cancel] verilmelidir (ör. "Hayır").
Future<bool> confirm(BuildContext context,
    {required String title, required String message, String ok = 'Evet', String cancel = 'Vazgeç', bool danger = false}) async {
  final result = await showDialog<bool>(
    context: context,
    builder: (c) => AlertDialog(
      title: Text(title),
      content: Text(message),
      actions: [
        TextButton(onPressed: () => Navigator.pop(c, false), child: Text(cancel)),
        FilledButton(
          style: danger ? FilledButton.styleFrom(backgroundColor: Theme.of(c).colorScheme.error) : null,
          onPressed: () => Navigator.pop(c, true),
          child: Text(ok),
        ),
      ],
    ),
  );
  return result ?? false;
}

/// Yükleniyor / hata (tekrar dene) / içerik.
class AsyncView<T> extends StatelessWidget {
  const AsyncView({super.key, required this.future, required this.builder, this.onRetry});
  final Future<T>? future;
  final Widget Function(BuildContext, T) builder;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) {
    return FutureBuilder<T>(
      future: future,
      builder: (context, snap) {
        if (snap.connectionState != ConnectionState.done) {
          return const Center(child: CircularProgressIndicator());
        }
        if (snap.hasError) return ErrorView(message: errorText(snap.error!), onRetry: onRetry);
        return builder(context, snap.data as T);
      },
    );
  }
}

class ErrorView extends StatelessWidget {
  const ErrorView({super.key, required this.message, this.onRetry});
  final String message;
  final VoidCallback? onRetry;

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(32),
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          Icon(Icons.cloud_off_outlined, size: 48, color: Brand.muted),
          const SizedBox(height: 12),
          Text(message, textAlign: TextAlign.center, style: TextStyle(color: Brand.muted)),
          if (onRetry != null) ...[
            const SizedBox(height: 16),
            OutlinedButton.icon(onPressed: onRetry, icon: const Icon(Icons.refresh), label: const Text('Tekrar dene')),
          ],
        ]),
      ),
    );
  }
}

class EmptyView extends StatelessWidget {
  const EmptyView({super.key, required this.icon, required this.title, this.message, this.action});
  final IconData icon;
  final String title;
  final String? message;
  final Widget? action;

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(32),
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          Icon(icon, size: 56, color: Brand.burgundy.withValues(alpha: 0.6)),
          const SizedBox(height: 16),
          Text(title, textAlign: TextAlign.center, style: Theme.of(context).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700)),
          if (message != null) ...[
            const SizedBox(height: 8),
            Text(message!, textAlign: TextAlign.center, style: TextStyle(color: Brand.muted)),
          ],
          if (action != null) ...[const SizedBox(height: 20), action!],
        ]),
      ),
    );
  }
}

/// Web sitesinin üst menüsü gibi üst çubuk: krem zemin, altında lacivert→bordo şerit.
/// [SiteAppBar.brand] sekme köklerinde başlık yerine logoyu gösterir.
class SiteAppBar extends AppBar {
  SiteAppBar({
    super.key,
    super.leading,
    super.automaticallyImplyLeading,
    super.title,
    super.actions,
    PreferredSizeWidget? bottom,
  }) : super(bottom: _stripeUnder(bottom));

  SiteAppBar.brand({super.key, super.actions})
      : super(
          title: const BrandWordmark(),
          automaticallyImplyLeading: false,
          titleSpacing: 16,
          toolbarHeight: 60,
          bottom: _stripeUnder(null),
        );

  static PreferredSizeWidget _stripeUnder(PreferredSizeWidget? bottom) => PreferredSize(
        preferredSize: Size.fromHeight((bottom?.preferredSize.height ?? 0) + 3),
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          ?bottom,
          const DecoratedBox(decoration: BoxDecoration(gradient: Brand.gradient), child: SizedBox(height: 3, width: double.infinity)),
        ]),
      );
}

/// Web sitesindeki marka: zarf-kalem işareti ve "BiMektubum" (Bi bordo italik, i'nin noktası kalp).
class BrandWordmark extends StatelessWidget {
  const BrandWordmark({super.key, this.size = 23});
  final double size;

  @override
  Widget build(BuildContext context) {
    final style = Brand.serif(size: size, weight: FontWeight.w700, color: Brand.navy, height: 1);
    final bi = style.copyWith(color: Brand.burgundy, fontStyle: FontStyle.italic);
    Widget mark = Image.asset('assets/images/mark.png', height: size * 1.45);
    // Koyu modda çizgiler kaybolmasın diye işaret açık zeminde.
    if (Brand.dark) {
      mark = Container(
        padding: const EdgeInsets.all(3),
        decoration: BoxDecoration(color: const Color(0xFFF7F6F0), borderRadius: BorderRadius.circular(6)),
        child: mark,
      );
    }
    return Semantics(
      label: 'BiMektubum',
      excludeSemantics: true,
      child: Row(mainAxisSize: MainAxisSize.min, children: [
        mark,
        SizedBox(width: size * 0.4),
        Row(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.baseline, textBaseline: TextBaseline.alphabetic, children: [
          // Noktasız ı'nın üstüne kalp (site.css .heart-i). Logo telefonun yazı boyutu ayarıyla büyümez: hem işaretle
          // orantılı kalır hem de kalbin konumu (ölçülen yazıyla) tutarlı olur.
          CustomPaint(foregroundPainter: _HeartDot(bi), child: Text('Bı', style: bi, textScaler: TextScaler.noScaling)),
          Text('Mektubum', style: style, textScaler: TextScaler.noScaling),
        ]),
      ]),
    );
  }
}

/// "Bı" yazısında ı'nın üstüne nokta yerine küçük kalp çizer. Ölçüm çizim anında yapılır (yazı tipi sonradan yüklenebilir).
class _HeartDot extends CustomPainter {
  _HeartDot(this.style);
  final TextStyle style;

  TextPainter _measure(String text, TextStyle s) => TextPainter(text: TextSpan(text: text, style: s), textDirection: TextDirection.ltr)..layout();

  @override
  void paint(Canvas canvas, Size size) {
    final fontSize = style.fontSize ?? 20;
    final b = _measure('B', style).width;
    final i = _measure('ı', style).width;
    final heart = _measure(
      String.fromCharCode(Icons.favorite.codePoint),
      TextStyle(fontFamily: Icons.favorite.fontFamily, fontSize: fontSize * 0.42, color: style.color, height: 1),
    );
    // İtalik ı yukarı doğru sağa yatık: kalp harfin üst ucuna denk gelsin.
    heart.paint(canvas, Offset(b + i * 0.62 - heart.width / 2, -fontSize * 0.08));
  }

  @override
  bool shouldRepaint(_HeartDot old) => old.style != style;
}

/// Web sayfalarındaki gibi Lora sayfa başlığı; sağında isteğe bağlı eylem butonu.
class PageHeading extends StatelessWidget {
  const PageHeading(this.title, {super.key, this.subtitle, this.action, this.padding = const EdgeInsets.fromLTRB(0, 4, 0, 16)});
  final String title;
  final String? subtitle;
  final Widget? action;
  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: padding,
      child: Row(crossAxisAlignment: CrossAxisAlignment.center, children: [
        Expanded(
          child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
            Text(title, style: Brand.serif(size: 25, color: Brand.navy, height: 1.2)),
            if (subtitle != null) ...[
              const SizedBox(height: 4),
              Text(subtitle!, style: TextStyle(color: Brand.muted)),
            ],
          ]),
        ),
        if (action != null) ...[const SizedBox(width: 12), action!],
      ]),
    );
  }
}

/// Web formlarındaki gibi alanın üstünde duran etiket; sağında isteğe bağlı bağlantı.
class FieldLabel extends StatelessWidget {
  const FieldLabel(this.text, {super.key, this.trailing});
  final String text;
  final Widget? trailing;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 6),
      child: Row(children: [
        Expanded(child: Text(text, style: TextStyle(color: Brand.ink, fontSize: 15))),
        ?trailing,
      ]),
    );
  }
}

/// Başlıklı beyaz kart.
class SectionCard extends StatelessWidget {
  const SectionCard({super.key, this.title, this.trailing, required this.child, this.padding = const EdgeInsets.all(16)});
  final String? title;
  final Widget? trailing;
  final Widget child;
  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Padding(
        padding: padding,
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          if (title != null) ...[
            // Başlık ve sağdaki bilgi sığmazsa alt alta geçer.
            Wrap(
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: 12,
              runSpacing: 2,
              children: [
                Text(title!, style: Brand.serif(size: 17, color: Brand.navy)),
                ?trailing,
              ],
            ),
            const SizedBox(height: 12),
          ],
          child,
        ]),
      ),
    );
  }
}

/// Mektup durumu rozeti.
class StatusChip extends StatelessWidget {
  const StatusChip({super.key, required this.status, required this.label});
  final String status;
  final String label;

  /// (zemin, yazı). Koyu modda zemin, yazı renginin saydam tonudur.
  static (Color, Color) colors(String status) {
    final (light, fg) = switch (status) {
      'Draft' => (const Color(0xFFECEAE3), Brand.muted),
      'AwaitingPayment' => (const Color(0xFFFFF1D6), Brand.warnTitle),
      'Paid' || 'InProduction' => (const Color(0xFFE3E6EF), Brand.navy),
      'Shipped' => (const Color(0xFFE1EEFB), Brand.tint(const Color(0xFF1F4F8A), const Color(0xFF8DB8EA))),
      'Delivered' => (const Color(0xFFE3F2E6), Brand.success),
      'Cancelled' => (const Color(0xFFF8E1E4), Brand.burgundy),
      _ => (const Color(0xFFEFECE2), Brand.muted),
    };
    return (Brand.dark ? fg.withValues(alpha: 0.18) : light, fg);
  }

  @override
  Widget build(BuildContext context) {
    final (bg, fg) = colors(status);
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(color: bg, borderRadius: BorderRadius.circular(20)),
      child: Text(label, style: TextStyle(color: fg, fontSize: 12, fontWeight: FontWeight.w700)),
    );
  }
}

/// Kart içindeki "etiket ...... değer" satırı.
class InfoRow extends StatelessWidget {
  const InfoRow(this.label, this.value, {super.key, this.bold = false, this.valueColor});
  final String label;
  final String value;
  final bool bold;
  final Color? valueColor;

  @override
  Widget build(BuildContext context) {
    final style = TextStyle(fontWeight: bold ? FontWeight.w700 : FontWeight.w400, fontSize: bold ? 16 : 14);
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      // Değer en çok satırın %60'ını kaplar; dar ekranda / büyük yazıda alt satıra geçer.
      child: LayoutBuilder(
        builder: (_, box) => Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Expanded(child: Text(label, style: style.copyWith(color: bold ? Brand.ink : Brand.muted))),
          const SizedBox(width: 12),
          ConstrainedBox(
            constraints: BoxConstraints(maxWidth: box.maxWidth * 0.6),
            child: Text(value, textAlign: TextAlign.end, style: style.copyWith(color: valueColor ?? Brand.ink)),
          ),
        ]),
      ),
    );
  }
}

/// Mektup durum geçmişi (zaman çizelgesi).
class Timeline extends StatelessWidget {
  const Timeline({super.key, required this.items});
  final List<({String title, String note, DateTime at, String status})> items;

  @override
  Widget build(BuildContext context) {
    return Column(children: [
      for (var i = 0; i < items.length; i++)
        IntrinsicHeight(
          child: Row(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
            SizedBox(
              width: 24,
              child: Column(children: [
                Container(
                  width: 14,
                  height: 14,
                  margin: const EdgeInsets.only(top: 3),
                  decoration: BoxDecoration(
                    shape: BoxShape.circle,
                    color: i == 0 ? StatusChip.colors(items[i].status).$2 : Brand.card,
                    border: Border.all(color: StatusChip.colors(items[i].status).$2, width: 2),
                  ),
                ),
                if (i < items.length - 1) Expanded(child: Container(width: 2, color: Brand.line)),
              ]),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: Padding(
                padding: const EdgeInsets.only(bottom: 16),
                child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                  Text(items[i].title, style: const TextStyle(fontWeight: FontWeight.w700)),
                  if (items[i].note.isNotEmpty) Text(items[i].note, style: TextStyle(color: Brand.ink)),
                  Text(dateTimeText(items[i].at), style: TextStyle(color: Brand.muted, fontSize: 12)),
                ]),
              ),
            ),
          ]),
        ),
    ]);
  }
}

class Stars extends StatelessWidget {
  const Stars({super.key, required this.rating, this.size = 18});
  final double rating;
  final double size;

  @override
  Widget build(BuildContext context) {
    return Row(mainAxisSize: MainAxisSize.min, children: [
      for (var i = 1; i <= 5; i++)
        Icon(
          rating >= i ? Icons.star_rounded : (rating >= i - 0.5 ? Icons.star_half_rounded : Icons.star_outline_rounded),
          size: size,
          color: const Color(0xFFE0A100),
        ),
    ]);
  }
}

/// Gradyanlı marka başlığı (giriş ekranı, hesap kartı).
class BrandHeader extends StatelessWidget {
  const BrandHeader({super.key, required this.child, this.padding = const EdgeInsets.all(20)});
  final Widget child;
  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: padding,
      decoration: BoxDecoration(gradient: Brand.gradient, borderRadius: BorderRadius.circular(18)),
      child: DefaultTextStyle.merge(style: const TextStyle(color: Colors.white), child: child),
    );
  }
}

/// Yeşil WhatsApp simgesi (web'deki _WhatsAppIcon ile aynı çizim).
class WhatsAppIcon extends StatelessWidget {
  const WhatsAppIcon({super.key, this.size = 24});
  final double size;

  @override
  Widget build(BuildContext context) =>
      Image.asset('assets/images/whatsapp.png', width: size, height: size, excludeFromSemantics: true);
}
