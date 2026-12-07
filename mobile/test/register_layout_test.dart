import 'dart:convert';

import 'package:bimektubum/api/api_client.dart';
import 'package:bimektubum/api/models.dart';
import 'package:bimektubum/screens/auth/register_screen.dart';
import 'package:bimektubum/state/session.dart';
import 'package:bimektubum/ui/theme.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

/// Kayıt ekranındaki yasal metin bağlantıları dar ekranda ve büyük yazıda taşmamalı.
void main() {
  final config = {
    'prices': {'basePrice': 290, 'extraPage': 30, 'photo': 20, 'document': 25, 'postcard': 35, 'coloredPaper': 15, 'coloredEnvelope': 15, 'scent': 40, 'mobilePaymentSurchargeRate': 0.3},
    for (final k in ['recipientTypes', 'paperColors', 'envelopeColors', 'fonts', 'inks', 'textSizes', 'acquisitionChannels'])
      k: [
        {'value': 'Other', 'label': 'Diğer'}
      ],
    'scents': [],
    'maxPhotos': 30,
    'maxPhotoBytes': 5242880,
    'maxContentLength': 25000,
    'charsPerPage': 2200,
    'charsPerLineBreak': 60,
    'minPasswordLength': 8,
    'loyaltyEnabled': true,
    'mobilePaymentAvailable': true,
    'paymentSimulation': true,
    'support': {'whatsAppNumber': '', 'whatsAppDisplay': '', 'email': null, 'hours': null},
  };

  for (final width in [320.0, 412.0]) {
    for (final scale in [1.0, 2.0]) {
      testWidgets('kayıt ekranı: ${width.toInt()} px, yazı x$scale', (tester) async {
        tester.view.devicePixelRatio = 1;
        tester.view.physicalSize = Size(width, 3000);
        addTearDown(tester.view.reset);
        final client = ApiClient(httpClient: MockClient((_) async => http.Response(jsonEncode({}), 200)));
        final session = Session(client: client)..settings = AppSettings.fromJson(config);
        await tester.pumpWidget(AppScope(
          session: session,
          child: MaterialApp(
            theme: buildTheme(Brightness.light),
            builder: (c, child) => MediaQuery(data: MediaQuery.of(c).copyWith(textScaler: TextScaler.linear(scale)), child: child!),
            home: const RegisterScreen(),
          ),
        ));
        await tester.pump();
        expect(find.text('KVKK Aydınlatma Metni'), findsOneWidget);
        expect(find.text('Gizlilik ve Çerez Politikası'), findsOneWidget);
        // Onay kutuları: üyelik sözleşmesi ve gizlilik politikası. KVKK Aydınlatma Metni kutusuz bilgi olarak gösterilir.
        expect(find.byType(CheckboxListTile), findsNWidgets(2));
        expect(find.textContaining('Kayıt olarak', findRichText: true), findsOneWidget);
        expect(tester.takeException(), isNull);
      });
    }
  }
}
