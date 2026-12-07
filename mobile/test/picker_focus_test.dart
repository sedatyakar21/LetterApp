import 'package:bimektubum/ui/address_fields.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

/// Koğuş no gibi bir metin alanına yazdıktan sonra cezaevi listesinden seçim yapılınca odak (ve klavye)
/// metin alanına geri dönmemeli.
void main() {
  testWidgets('seçim listesi açılınca metin alanının odağı kalkar ve geri dönmez', (tester) async {
    final focus = FocusNode();
    String? chosen;
    await tester.pumpWidget(MaterialApp(
      home: Scaffold(
        body: StatefulBuilder(
          builder: (context, setState) => Column(children: [
            TextField(focusNode: focus, decoration: const InputDecoration(labelText: 'Koğuş no')),
            PickerField(
              label: 'Cezaevi',
              value: chosen ?? '',
              items: const ['Afyon E Tipi Kapalı Cezaevi', 'Afyon T Tipi Kapalı Cezaevi'],
              onChanged: (v) => setState(() => chosen = v),
            ),
          ]),
        ),
      ),
    ));

    await tester.tap(find.byType(TextField));
    await tester.enterText(find.byType(TextField), 'S3');
    expect(focus.hasFocus, isTrue);

    await tester.tap(find.text('Cezaevi'));
    await tester.pumpAndSettle();
    expect(focus.hasFocus, isFalse);

    await tester.tap(find.text('Afyon T Tipi Kapalı Cezaevi').last);
    await tester.pumpAndSettle();

    expect(chosen, 'Afyon T Tipi Kapalı Cezaevi');
    expect(focus.hasFocus, isFalse);
    expect(tester.testTextInput.isVisible, isFalse);
    focus.dispose();
  });
}
