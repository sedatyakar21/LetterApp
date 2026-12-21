import 'dart:convert';

import 'package:bimektubum/api/api_client.dart';
import 'package:bimektubum/api/models.dart';
import 'package:bimektubum/screens/site_menu.dart';
import 'package:bimektubum/state/session.dart';
import 'package:bimektubum/ui/common.dart';
import 'package:bimektubum/ui/theme.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

/// ☰ menüsündeki üye bölümü: web'deki açılır menüyle aynı sıra.
AppSettings _settings(String? whatsApp) => AppSettings.fromJson({
      'prices': {
        'basePrice': 290,
        'extraPage': 30,
        'photo': 20,
        'postcard': 35,
        'coloredPaper': 15,
        'coloredEnvelope': 15,
        'scent': 40,
        'mobilePaymentSurchargeRate': 0.3,
      },
      for (final k in ['recipientTypes', 'paperColors', 'envelopeColors', 'fonts', 'inks', 'acquisitionChannels'])
        k: [
          {'value': 'White', 'label': 'Beyaz'}
        ],
      'scents': <Object>[],
      'maxPhotos': 30,
      'maxPhotoBytes': 5242880,
      'maxContentLength': 25000,
      'charsPerPage': 2200,
      'charsPerLineBreak': 60,
      'minPasswordLength': 8,
      'loyaltyEnabled': true,
      'mobilePaymentAvailable': true,
      'paymentSimulation': true,
      'support': {'whatsAppNumber': whatsApp, 'whatsAppDisplay': null, 'email': null, 'hours': null},
    });

Future<void> _openMenu(WidgetTester tester, {String? whatsApp}) async {
  tester.view.physicalSize = const Size(400, 1000);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  final session = Session(client: ApiClient(httpClient: MockClient((_) async => http.Response(jsonEncode({}), 200))))
    ..settings = _settings(whatsApp)
    ..me = Me.fromJson({
      'fullName': 'Deneme Üye',
      'email': 'uye@example.com',
      'phone': '05000000000',
      'memberSince': '2026-01-01T00:00:00',
      'birthDate': null,
      'referralCode': 'ABC',
      'referredCount': 0,
      'googleLinked': false,
      'pointsBalance': 0,
      'pointValue': 1,
      'loyaltyEnabled': true,
    });
  await tester.pumpWidget(AppScope(
    session: session,
    child: MaterialApp(
      theme: buildTheme(Brightness.light),
      home: ShellScope(
        page: ShellPage.home,
        select: (_) {},
        writeLetter: () {},
        child: Scaffold(appBar: SiteAppBar.brand(actions: const [SiteMenuButton()])),
      ),
    ),
  ));
  await tester.tap(find.byType(SiteMenuButton));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('üye bölümü: Hesabım, Puanlarım, Özlem Sayacı, WhatsApp Yardım, Çıkış Yap', (tester) async {
    await _openMenu(tester, whatsApp: '905000000000');
    final tops = [
      for (final label in ['👤 Hesabım', '🎁 Puanlarım', '❤️ Özlem Sayacı', 'WhatsApp Yardım', 'Çıkış Yap'])
        tester.getTopLeft(find.text(label)).dy
    ];
    expect(tops, [...tops]..sort());
    expect(find.byType(WhatsAppIcon), findsOneWidget);
    expect(find.text('Mektuplarım'), findsOneWidget); // ana listede kalır
    expect(find.text('✉️ Mektuplarım'), findsNothing);
  });

  testWidgets('WhatsApp numarası tanımlı değilse satır görünmez', (tester) async {
    await _openMenu(tester);
    expect(find.text('WhatsApp Yardım'), findsNothing);
    expect(find.text('❤️ Özlem Sayacı'), findsOneWidget);
  });
}
