import 'dart:convert';

import 'package:bimektubum/api/api_client.dart';
import 'package:bimektubum/api/models.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

Map<String, dynamic> _config() => {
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
      for (final k in [
        'recipientTypes',
        'paperColors',
        'envelopeColors',
        'fonts',
        'inks',
        'acquisitionChannels'
      ])
        k: [
          {'value': 'White', 'label': 'Beyaz'}
        ],
      'scents': [
        {'id': 's1', 'name': 'Manolya'},
        {'id': 's2', 'name': 'Lavanta'}
      ],
      'maxPhotos': 30,
      'maxPhotoBytes': 5242880,
      'maxContentLength': 25000,
      'charsPerPage': 2200,
      'charsPerLineBreak': 60,
      'minPasswordLength': 8,
      'loyaltyEnabled': true,
      'mobilePaymentAvailable': true,
      'paymentSimulation': true,
      'support': {'whatsAppNumber': '905434277791', 'whatsAppDisplay': '0543 427 77 91', 'email': null, 'hours': null},
    };

void main() {
  group('AppSettings.pageCount (eski sunucu: karakter sayısıyla kaba tahmin)', () {
    final s = AppSettings.fromJson(_config());

    test('boş metin 1 sayfa', () => expect(s.pageCount('', 'Serif', 'Medium'), 1));
    test('2200 karakter 1 sayfa, 2201 karakter 2 sayfa', () {
      expect(s.pageCount('a' * 2200, 'Serif', 'Medium'), 1);
      expect(s.pageCount('a' * 2201, 'Serif', 'Medium'), 2);
    });
  });

  group('AppSettings.pageCount (sunucudaki LetterPages kuralıyla aynı)', () {
    final s = AppSettings.fromJson({
      ..._config(),
      'pageLayout': {
        'firstPageLines': 25,
        'otherPageLines': 30,
        'charsPerLine': {
          'Serif': {'Small': 98, 'Medium': 83, 'Large': 69},
          'Handwriting': {'Small': 96, 'Medium': 81, 'Large': 67},
        },
      },
    });

    test('boş metin 1 sayfa', () => expect(s.pageCount('', 'Serif', 'Medium'), 1));
    test('ilk sayfaya 25 satır, sonrakilere 30 satır sığar', () {
      expect(s.pageCount(List.filled(25, 'a').join('\n'), 'Serif', 'Medium'), 1);
      expect(s.pageCount(List.filled(26, 'a').join('\n'), 'Serif', 'Medium'), 2);
      expect(s.pageCount(List.filled(55, 'a').join('\n'), 'Serif', 'Medium'), 2);
      expect(s.pageCount(List.filled(56, 'a').join('\n'), 'Serif', 'Medium'), 3);
    });
    test('uzun paragraf yazı boyutuna göre satırlara bölünür', () {
      // 83 × 25 karakter: Orta boyutta tam 25 satır (1 sayfa), Büyük boyutta 31 satır (2 sayfa).
      expect(s.pageCount('a' * (83 * 25), 'Serif', 'Medium'), 1);
      expect(s.pageCount('a' * (83 * 25), 'Serif', 'Large'), 2);
    });
    test('boş satır da bir satır sayılır, sondaki satır sonları sayılmaz', () {
      expect(s.pageCount('${List.filled(25, 'a').join('\n')}\n\n\n', 'Serif', 'Medium'), 1);
      expect(s.pageCount(List.filled(13, 'a').join('\n\n'), 'Serif', 'Medium'), 1); // 25 satır
    });
    test('etiket bulunamazsa değerin kendisi döner', () => expect(s.label(s.paperColors, 'Pink'), 'Pink'));
    test('kokular yönetim panelindeki listeden gelir', () {
      expect(s.scents.map((x) => x.name), ['Manolya', 'Lavanta']);
      expect(s.scents.first.id, 's1');
    });
    test('eski sunucu belge sınırı göndermezse varsayılanlar kullanılır', () {
      expect(s.maxDocuments, 20);
      expect(s.maxDocumentBytes, 10 * 1024 * 1024);
    });
  });

  group('WhatsApp destek bağlantısı', () {
    test('numara varsa hazır mesajlı wa.me bağlantısı', () {
      final uri = AppSettings.fromJson(_config()).support.whatsAppUri!;
      expect('${uri.host}${uri.path}', 'wa.me/905434277791');
      expect(uri.queryParameters['text'], contains('BiMektubum uygulaması hakkında yardım'));
    });
    test('numara yoksa bağlantı da yok', () {
      expect(Support(null, null, null, null).whatsAppUri, isNull);
      expect(Support('', '', null, null).whatsAppUri, isNull);
    });
  });

  group('Locations (il / ilçe)', () {
    final loc = Locations.fromJson([
      {'name': 'Ankara', 'districts': ['Çankaya', 'Keçiören']},
      {'name': 'Iğdır', 'districts': ['Merkez']},
      {'name': 'İstanbul', 'districts': ['Kadıköy', 'Üsküdar']},
    ]);

    test('Türkçe karakter ve büyük/küçük harf farkı yok sayılır', () {
      expect(loc.find('Istanbul')?.name, 'İstanbul');
      expect(loc.find(' ISTANBUL ')?.name, 'İstanbul');
      expect(loc.find('igdir')?.name, 'Iğdır');
      expect(loc.find('Atlantis'), isNull);
    });
    test('ilçe yazımı listedekine çevrilir', () {
      expect(loc.findDistrict(loc.find('İstanbul'), 'Kadikoy'), 'Kadıköy');
      expect(loc.findDistrict(loc.find('Ankara'), 'cankaya'), 'Çankaya');
      expect(loc.findDistrict(loc.find('Ankara'), 'Kadıköy'), isNull);
    });
  });

  group('LetterDraft.toJson', () {
    test('standart alıcıda ek bilgi gönderilmez; kartpostal seçilmediyse null', () {
      final j = LetterDraft(recipientType: 'Standard', recipientDetail: 'x').toJson();
      expect(j['recipientDetail'], isNull);
      expect(j['postcardIds'], isEmpty);
    });
    test('yeni mektupta varsayılan alıcı türü cezaevi', () => expect(LetterDraft().recipientType, 'Inmate'));
    test('baba adı ve koğuş yalnızca cezaevi alıcısında gönderilir', () {
      final inmate = LetterDraft(recipientType: 'Inmate', recipientFatherName: 'Ali', recipientWard: 'B-12').toJson();
      expect(inmate['recipientFatherName'], 'Ali');
      expect(inmate['recipientWard'], 'B-12');
      final soldier = LetterDraft(recipientType: 'Soldier', recipientFatherName: 'Ali', recipientWard: 'B-12').toJson();
      expect(soldier['recipientFatherName'], isNull);
      expect(soldier['recipientWard'], isNull);
    });
    test('seçilen kartpostalların kimlikleri sırasıyla gönderilir', () {
      final j = LetterDraft(postcardIds: ['a', 'b']).toJson();
      expect(j['postcardIds'], ['a', 'b']);
      expect(j.containsKey('postcardId'), isFalse);
    });
    test('her taslağın kendi kartpostal listesi vardır', () {
      final a = LetterDraft()..postcardIds.add('x');
      expect(LetterDraft().postcardIds, isEmpty);
      expect(a.postcardIds, ['x']);
    });
  });

  group('PostcardInfo', () {
    test('katalog kaydı ve eski (görselsiz) sipariş okunur', () {
      final p = PostcardInfo.fromJson({'id': 'x', 'title': 'Gül Bahçesi', 'category': 'Aşk', 'imageUrl': '/kartpostal/x/gorsel'});
      expect(p.title, 'Gül Bahçesi');
      expect(p.imageUrl, '/kartpostal/x/gorsel');
      final legacy = PostcardInfo.fromJson({'id': null, 'title': 'Aşk #2', 'category': 'Aşk', 'imageUrl': null});
      expect(legacy.id, isNull);
      expect(legacy.imageUrl, isNull);
    });
  });

  group('ApiClient hata mesajları', () {
    ApiClient client(int status, Object? body) => ApiClient(
        httpClient: MockClient((_) async => http.Response.bytes(
            utf8.encode(body == null ? '' : jsonEncode(body)), status,
            headers: {'content-type': 'application/json; charset=utf-8'})));

    test('sunucunun Türkçe mesajı gösterilir', () async {
      final c = client(400, {'message': 'E-posta veya şifre hatalı.'});
      expect(() => c.get('/x'), throwsA(isA<ApiException>().having((e) => e.message, 'message', 'E-posta veya şifre hatalı.')));
    });
    test('doğrulama hatasında ilk alan mesajı', () async {
      final c = client(400, {
        'errors': {
          'Email': ['Geçerli bir e-posta girin.']
        }
      });
      expect(() => c.get('/x'), throwsA(isA<ApiException>().having((e) => e.message, 'message', 'Geçerli bir e-posta girin.')));
    });
    test('500 hatasında genel mesaj', () async {
      final c = client(500, null);
      expect(() => c.get('/x'), throwsA(isA<ApiException>().having((e) => e.statusCode, 'statusCode', 500)));
    });
    test('başarılı yanıt JSON olarak çözülür (Türkçe karakterler korunur)', () async {
      final c = client(200, {'name': 'Ayşe Işık'});
      expect((await c.get('/x'))['name'], 'Ayşe Işık');
    });
  });
}
