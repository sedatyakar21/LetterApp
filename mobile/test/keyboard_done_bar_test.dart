import 'package:bimektubum/ui/keyboard_done_bar.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

Widget _app({required double keyboard, required FocusNode focus}) => MaterialApp(
      builder: (context, child) => MediaQuery(
        data: MediaQuery.of(context).copyWith(viewInsets: EdgeInsets.only(bottom: keyboard)),
        child: KeyboardDoneBar(child: child!),
      ),
      home: Scaffold(body: TextField(focusNode: focus, maxLines: null)),
    );

void main() {
  testWidgets('iOS: klavye açıkken "Bitti" görünür ve klavyeyi kapatır', (tester) async {
    debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
    final focus = FocusNode();
    await tester.pumpWidget(_app(keyboard: 300, focus: focus));
    focus.requestFocus();
    await tester.pump();
    expect(focus.hasFocus, isTrue);
    expect(find.text('Bitti'), findsOneWidget);
    await tester.tap(find.text('Bitti'));
    await tester.pump();
    expect(focus.hasFocus, isFalse);
    debugDefaultTargetPlatformOverride = null;
  });

  testWidgets('iOS: klavye kapalıyken çubuk yok', (tester) async {
    debugDefaultTargetPlatformOverride = TargetPlatform.iOS;
    await tester.pumpWidget(_app(keyboard: 0, focus: FocusNode()));
    expect(find.text('Bitti'), findsNothing);
    debugDefaultTargetPlatformOverride = null;
  });

  testWidgets('Android: çubuk gösterilmez (sistem geri tuşu klavyeyi kapatır)', (tester) async {
    debugDefaultTargetPlatformOverride = TargetPlatform.android;
    await tester.pumpWidget(_app(keyboard: 300, focus: FocusNode()));
    expect(find.text('Bitti'), findsNothing);
    debugDefaultTargetPlatformOverride = null;
  });
}
