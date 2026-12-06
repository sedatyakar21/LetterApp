import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:bimektubum/ui/rich_text_controller.dart';

/// Kullanıcının yazması / silmesi gibi: metin ve imleç birlikte değişir.
void type(RichTextController c, String text, {int? at}) {
  final o = at ?? c.selection.baseOffset;
  final t = c.text.replaceRange(o, o, text);
  c.value = TextEditingValue(text: t, selection: TextSelection.collapsed(offset: o + text.length));
}

void select(RichTextController c, int start, int end) =>
    c.selection = TextSelection(baseOffset: start, extentOffset: end);

void main() {
  test('seçili metin kalın yapılır, HTML web editörüyle aynı biçimde çıkar', () {
    final c = RichTextController.fromContent('Merhaba annecim');
    select(c, 8, 15);
    c.toggle(RichAttr.bold);
    expect(c.isActive(RichAttr.bold), isTrue);
    expect(c.toHtml(), 'Merhaba <b>annecim</b>');
    expect(c.hasFormatting, isTrue);
  });

  test('seçimin tamamı kalınsa tekrar basınca kalınlık kalkar', () {
    final c = RichTextController.fromContent('abc');
    select(c, 0, 3);
    c.toggle(RichAttr.bold);
    c.toggle(RichAttr.bold);
    expect(c.toHtml(), 'abc');
    expect(c.hasFormatting, isFalse);
  });

  test('imleçteyken basılan biçim yazılan yeni metne uygulanır, imleç taşınınca unutulur', () {
    final c = RichTextController.fromContent('Selam ');
    c.selection = const TextSelection.collapsed(offset: 6);
    c.toggle(RichAttr.italic);
    type(c, 'canım');
    expect(c.toHtml(), 'Selam <i>canım</i>');
    // Biçimli metnin sonunda yazmaya devam edince biçim sürer.
    type(c, '!');
    expect(c.toHtml(), 'Selam <i>canım!</i>');
    // Başa gidip yazınca düz metin (ilk harfin biçimi) kullanılır.
    c.selection = const TextSelection.collapsed(offset: 0);
    type(c, '> ');
    expect(c.toHtml(), '&gt; Selam <i>canım!</i>');
  });

  test('düzenlemelerde biçim metinle birlikte kayar; silinen harflerin biçimi gider', () {
    final c = RichTextController.fromContent('a b c');
    select(c, 2, 3);
    c.toggle(RichAttr.underline);
    expect(c.toHtml(), 'a <u>b</u> c');
    type(c, 'xx', at: 0);
    expect(c.toHtml(), 'xxa <u>b</u> c');
    // Altı çizili "b" silinir.
    c.value = const TextEditingValue(text: 'xxa  c', selection: TextSelection.collapsed(offset: 4));
    expect(c.toHtml(), 'xxa  c');
  });

  test('biçimi temizle seçili metnin tüm biçimini (renk dahil) kaldırır', () {
    final c = RichTextController.fromContent('Sevgili dostum',
        html: '<b><i>Sevgili</i></b> <span class="rt-ink-Burgundy">dostum</span>');
    expect(c.text, 'Sevgili dostum');
    select(c, 0, c.text.length);
    c.clearFormatting();
    expect(c.toHtml(), 'Sevgili dostum');
  });

  test('sunucudan gelen biçimli metin aynen geri yazılır; düz metin uyuşmazsa biçim kullanılmaz', () {
    const html = '<b>Kalın</b> &amp; <i><u>ikisi</u></i>\n<span class="rt-ink-Navy">lacivert</span>';
    final c = RichTextController.fromContent('Kalın & ikisi\nlacivert', html: html);
    expect(c.toHtml(), html);

    final stale = RichTextController.fromContent('başka metin', html: html);
    expect(stale.text, 'başka metin');
    expect(stale.hasFormatting, isFalse);
  });

  test('metin alanında biçimli parçalar ayrı stillerle çizilir', () {
    final c = RichTextController.fromContent('a b', html: 'a <b>b</b>');
    final span = c.buildTextSpan(
        context: _FakeContext(), style: const TextStyle(fontSize: 16), withComposing: false);
    final children = span.children!.cast<TextSpan>();
    expect(children.map((s) => s.text), ['a ', 'b']);
    expect(children[1].style?.fontWeight, FontWeight.w700);
  });
}

class _FakeContext extends Fake implements BuildContext {}
