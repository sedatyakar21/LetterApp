import 'dart:convert';

import 'package:bimektubum/api/api_client.dart';
import 'package:bimektubum/api/models.dart';
import 'package:bimektubum/screens/letters/letter_detail_screen.dart';
import 'package:bimektubum/screens/letters/letter_editor_screen.dart';
import 'package:bimektubum/state/session.dart';
import 'package:bimektubum/ui/theme.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:intl/date_symbol_data_local.dart';

/// Ödemeden sonra açılan mektup ekranı: dar telefon, tablet ve büyük yazı boyutunda taşma olmamalı.
Map<String, dynamic> _letter(String status,
        {Map<String, dynamic>? pending, int photos = 0, bool editable = false, bool invoice = false}) =>
    {
      'id': 'x',
      'senderName': 'Deniz Uzunsoyadlıgiller',
      'senderAddress': {'line': 'Yeni Mahalle Uzunca Cadde No:128 Daire 17', 'district': 'Silivri', 'city': 'İstanbul', 'postalCode': ''},
      'recipientName': 'Muhammed Abdurrahman Karabacakoğlugillerden',
      'recipientType': 'Inmate',
      'recipientDetail': 'Marmara (Silivri) 5 No.lu L Tipi Kapalı Ceza İnfaz Kurumu Müdürlüğü',
      'recipientAddress': {'line': 'Yeni Mahalle Uzunca Cadde No:128 Daire 17', 'district': 'Silivri', 'city': 'İstanbul', 'postalCode': ''},
      'recipientNote': 'Baba adı: Abdülkadir · Koğuş: B-12',
      'content': '${'Burada günler uzun geçiyor ama mektupların bana iyi geliyor. ' * 60}${'A' * 70}',
      'paper': 'Cream',
      'envelope': 'Kraft',
      'font': 'Serif',
      'ink': 'Navy',
      'textSize': 'Large',
      'scent': {'id': 's', 'name': 'Bahar Çiçekleri'},
      'postcards': [
        {'id': null, 'title': 'Çok uzun adlı bir kartpostal tasarımı örneği', 'category': 'Aşk', 'imageUrl': null}
      ],
      'status': status,
      'statusLabel': status == 'Paid' ? 'Ödendi' : 'Ödeme Bekleniyor',
      'pageCount': 3,
      'paidAmount': status == 'Paid' ? 12405.50 : null,
      'paymentMethod': 'Card',
      'trackingCode': 'RR123456789TR000000',
      'carrier': 'PTT',
      'carrierLastMovement': 'Gönderi Silivri posta işleme merkezine ulaştı',
      'carrierLastMovementAt': '2026-12-01T10:00:00',
      'photos': [
        for (var i = 0; i < photos; i++)
          {'id': 'p$i', 'fileName': 'IMG_20261201_cok_uzun_fotograf_dosya_adi_ornegi_$i.jpg', 'url': '/p/$i'}
      ],
      'history': [
        {'status': status, 'statusLabel': 'Ödendi', 'note': 'Ödeme alındı; kampanya: Yeni Üyelere Hoş Geldin', 'at': '2026-12-01T10:00:00'}
      ],
      'isEditable': editable,
      'canCancel': true,
      'canDelete': false,
      'canChangeAddress': true,
      'pointsUsed': 1250.5,
      'pointsDiscount': 125.05,
      'pointsToEarn': 40.5,
      'campaignTitle': 'Yeni Üyelere Hoş Geldin Kampanyası',
      'campaignDiscount': 58.0,
      'createdAt': '2026-12-01T10:00:00',
      'canReview': status == 'Paid',
      'review': null,
      'pendingPayment': pending,
      'documents': [
        {'id': 'd', 'fileName': 'cok-uzun-dosya-adi-olan-vekaletname-ve-dilekce-belgesi.pdf', 'isPdf': true, 'url': '/d', 'pageCount': 3}
      ],
      'invoices': [
        if (invoice)
          {'id': 'f', 'fileName': 'BMK2026000000123-e-arsiv-fatura.pdf', 'isPdf': true, 'url': '/f', 'addedAt': '2026-12-02T09:00:00'}
      ],
      'invoicePending': !invoice && status == 'Paid',
    };

Map<String, dynamic> _config({double? reviewReward = 25}) => {
      'reviewReward': ?reviewReward,
      'prices': {
        'basePrice': 290, 'extraPage': 30, 'photo': 20, 'document': 25, 'postcard': 35, 'coloredPaper': 15,
        'coloredEnvelope': 15, 'scent': 40, 'mobilePaymentSurchargeRate': 0.3,
      },
      for (final k in ['recipientTypes', 'paperColors', 'envelopeColors', 'fonts', 'inks', 'textSizes', 'acquisitionChannels'])
        k: [
          {'value': 'White', 'label': 'Beyaz'}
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

void main() {
  setUpAll(() => initializeDateFormatting('tr_TR'));

  final bank = {
    'merchantOid': 'MK1',
    'amount': 12405.5,
    'formUrl': null,
    'simulation': false,
    'createdAt': '2026-12-01T10:00:00',
    'bankTransfer': {
      'bankName': 'Türkiye Cumhuriyeti Ziraat Bankası A.Ş.',
      'accountHolder': 'BiMektubum Mektup ve Posta Hizmetleri Ltd. Şti.',
      'iban': 'TR00 0000 0000 0000 0000 0000 00',
      'amount': 12405.5,
      'discount': 620.25,
      'reference': 'A1B2C3D4',
      'note': 'Açıklamaya sipariş numaranızı yazın.',
      'dueAt': '2026-12-04T10:00:00Z',
    },
  };

  for (final (name, json) in [
    ('1 fotoğraf', _letter('Paid', photos: 1)),
    ('7 fotoğraf', _letter('Paid', photos: 7)),
    ('30 fotoğraf', _letter('Paid', photos: 30)),
    ('taslak 7 fotoğraf', _letter('Draft', photos: 7, editable: true)),
    ('ödendi', _letter('Paid')), ('faturalı', _letter('Delivered', invoice: true)), ('havale bekliyor', _letter('AwaitingPayment', pending: bank, photos: 4))
  ]) {
    for (final width in [280.0, 320.0, 390.0, 820.0]) {
      for (final scale in [1.0, 1.5, 2.0]) {
        testWidgets('$name: ${width.toInt()} px, yazı x$scale', (tester) async {
          tester.view.devicePixelRatio = 1;
          tester.view.physicalSize = Size(width, 5000);
          addTearDown(tester.view.reset);
          final client = ApiClient(
              httpClient: MockClient((_) async => http.Response.bytes(utf8.encode(jsonEncode(json)), 200,
                  headers: {'content-type': 'application/json; charset=utf-8'})));
          final session = Session(client: client)..settings = AppSettings.fromJson(_config());
          await tester.pumpWidget(AppScope(
            session: session,
            child: MaterialApp(
              theme: buildTheme(Brightness.light),
              builder: (c, child) =>
                  MediaQuery(data: MediaQuery.of(c).copyWith(textScaler: TextScaler.linear(scale)), child: child!),
              home: const LetterDetailScreen(letterId: 'x'),
            ),
          ));
          await tester.pumpAndSettle();
          expect(find.textContaining('Muhammed'), findsWidgets);
          // Faturalı siparişte fatura listelenir; ödenmiş ama faturasızda "hazırlanınca görünecek" bilgisi çıkar.
          // (Büyük yazıda kart ekranın altında kalır; tembel liste onu kurmaz.)
          if (scale == 1.0 && (json['invoices'] as List).isNotEmpty) expect(find.textContaining('e-arsiv-fatura.pdf'), findsOneWidget);
          if (scale == 1.0 && json['invoicePending'] == true) expect(find.textContaining('hazırlanınca burada görünecek'), findsOneWidget);
          expect(tester.takeException(), isNull);
        });
      }
    }
  }

  for (final (reward, visible) in [(25.0, true), (0.0, false), (null, false)]) {
    testWidgets('yorum puanı bilgisi: ${reward ?? 'eski sunucu'}', (tester) async {
      tester.view.devicePixelRatio = 1;
      tester.view.physicalSize = const Size(390, 5000);
      addTearDown(tester.view.reset);
      final client = ApiClient(
          httpClient: MockClient((_) async => http.Response.bytes(utf8.encode(jsonEncode(_letter('Paid'))), 200,
              headers: {'content-type': 'application/json; charset=utf-8'})));
      await tester.pumpWidget(AppScope(
        session: Session(client: client)..settings = AppSettings.fromJson(_config(reviewReward: reward)),
        child: MaterialApp(theme: buildTheme(Brightness.light), home: const LetterDetailScreen(letterId: 'x')),
      ));
      await tester.pumpAndSettle();
      expect(find.text('Yorumu gönder'), findsOneWidget);
      expect(find.textContaining('onaylanınca 25 MektupPuan'), visible ? findsOneWidget : findsNothing);
      expect(find.textContaining('MektupPuan kazanırsınız'), visible ? findsOneWidget : findsNothing);
    });
  }

  // Düzenleme ekranının adımları (ödeme hariç) birlikte kurulur; fotoğraflı taslakta hiçbiri taşmamalı.
  for (final width in [320.0, 390.0, 820.0]) {
    for (final scale in [1.0, 1.5, 2.0]) {
      testWidgets('fotoğraflı taslağı düzenle: ${width.toInt()} px, yazı x$scale', (tester) async {
        tester.view.devicePixelRatio = 1;
        tester.view.physicalSize = Size(width, 5000);
        addTearDown(tester.view.reset);
        final client = ApiClient(httpClient: MockClient((_) async => http.Response('[]', 200)));
        final session = Session(client: client)..settings = AppSettings.fromJson(_config());
        await tester.pumpWidget(AppScope(
          session: session,
          child: MaterialApp(
            theme: buildTheme(Brightness.light),
            builder: (c, child) =>
                MediaQuery(data: MediaQuery.of(c).copyWith(textScaler: TextScaler.linear(scale)), child: child!),
            home: LetterEditorScreen(letter: Letter.fromJson(_letter('Draft', photos: 7, editable: true))),
          ),
        ));
        await tester.pump(const Duration(seconds: 1));
        expect(tester.takeException(), isNull);
      });
    }
  }
}