import 'dart:convert';

import 'package:bimektubum/api/api_client.dart';
import 'package:bimektubum/screens/letters/letters_screen.dart';
import 'package:bimektubum/state/session.dart';
import 'package:bimektubum/ui/theme.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:intl/date_symbol_data_local.dart';

/// Mektuplarım: web'deki gibi Gönderilmeyenler / Gönderilenler sekmeleri ve yeni mektupta taslak uyarısı.
Map<String, dynamic> _summary(String id, String status, String name) => {
      'id': id,
      'recipientName': name,
      'recipientType': 'Inmate',
      'status': status,
      'statusLabel': status,
      'preview': 'Merhaba $name',
      'updatedAt': '2026-12-01T10:00:00',
      'trackingCode': null,
    };

Future<GlobalKey<LettersScreenState>> _pump(WidgetTester tester, List<Map<String, dynamic>> letters,
    {double scale = 1.0}) async {
  final client = ApiClient(
      httpClient: MockClient((_) async => http.Response.bytes(utf8.encode(jsonEncode(letters)), 200,
          headers: {'content-type': 'application/json; charset=utf-8'})));
  final key = GlobalKey<LettersScreenState>();
  await tester.pumpWidget(AppScope(
    session: Session(client: client),
    child: MaterialApp(
      theme: buildTheme(Brightness.light),
      builder: (c, child) => MediaQuery(data: MediaQuery.of(c).copyWith(textScaler: TextScaler.linear(scale)), child: child!),
      home: LettersScreen(key: key),
    ),
  ));
  await tester.pumpAndSettle();
  return key;
}

void main() {
  setUpAll(() => initializeDateFormatting('tr_TR'));

  final letters = [
    _summary('1', 'Draft', 'Taslak Ali'),
    _summary('2', 'AwaitingPayment', 'Bekleyen Veli'),
    _summary('3', 'Cancelled', 'İptal Ayşe'),
    _summary('4', 'Shipped', 'Kargodaki Can'),
    _summary('5', 'Delivered', 'Teslim Deniz'),
  ];

  testWidgets('taslak varken Gönderilmeyenler açılır, sekme değişince Gönderilenler listelenir', (tester) async {
    await _pump(tester, letters);
    expect(find.text('Taslak Ali'), findsOneWidget);
    expect(find.text('Bekleyen Veli'), findsOneWidget);
    expect(find.text('İptal Ayşe'), findsOneWidget);
    expect(find.text('Kargodaki Can'), findsNothing);
    expect(find.text('3'), findsOneWidget); // Gönderilmeyenler sayısı
    expect(find.text('2'), findsOneWidget); // Gönderilenler sayısı

    await tester.tap(find.text('Gönderilenler'));
    await tester.pumpAndSettle();
    expect(find.text('Kargodaki Can'), findsOneWidget);
    expect(find.text('Teslim Deniz'), findsOneWidget);
    expect(find.text('Taslak Ali'), findsNothing);
  });

  testWidgets('hepsi gönderildiyse Gönderilenler açılır', (tester) async {
    await _pump(tester, [letters[3], letters[4]]);
    expect(find.text('Kargodaki Can'), findsOneWidget);
    await tester.tap(find.text('Gönderilmeyenler'));
    await tester.pumpAndSettle();
    expect(find.textContaining('Bekleyen mektubunuz yok'), findsOneWidget);
  });

  testWidgets('yeni mektupta taslak varsa uyarı çıkar; birden çok taslakta listeye dönülür', (tester) async {
    final key = await _pump(tester, [letters[0], _summary('6', 'Draft', 'Taslak Zeynep'), letters[3]]);
    await tester.tap(find.text('Gönderilenler'));
    await tester.pumpAndSettle();

    key.currentState!.write();
    await tester.pumpAndSettle();
    expect(find.text('📝 Yarım kalmış 2 mektubunuz var'), findsOneWidget);

    await tester.tap(find.text('Taslaklarıma git'));
    await tester.pumpAndSettle();
    expect(find.byType(AlertDialog), findsNothing);
    expect(find.text('Taslak Zeynep'), findsOneWidget); // Gönderilmeyenler sekmesine geçildi
  });

  testWidgets('tek taslakta doğrudan taslağa devam etmek önerilir', (tester) async {
    final key = await _pump(tester, letters);
    key.currentState!.write();
    await tester.pumpAndSettle();
    expect(find.text('📝 Yarım kalmış bir mektubunuz var'), findsOneWidget);
    expect(find.text('Taslağa devam et'), findsOneWidget);
    expect(find.text('Yeni mektup yaz'), findsOneWidget);
  });
}