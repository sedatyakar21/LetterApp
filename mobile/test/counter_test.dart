import 'package:bimektubum/screens/counter/counter_settings.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  final start = DateTime(2023, 10, 1, 8, 30);

  test('Geçen süre gün / saat / dakika / saniye olarak bölünür', () {
    final s = CounterSettings(date: start);
    final p = CounterParts.at(s, start.add(const Duration(days: 1143, hours: 9, minutes: 13, seconds: 1)));
    expect([p.days, p.hours, p.minutes, p.seconds], [1143, 9, 13, 1]);
    expect(p.finished, isFalse);
  });

  test('Geçen süre sayacı tarih gelmeden 0 gösterir', () {
    final p = CounterParts.at(CounterSettings(date: start), start.subtract(const Duration(hours: 5)));
    expect([p.days, p.hours, p.minutes, p.seconds], [0, 0, 0, 0]);
  });

  test('Kalan süre sayacı hedefe kadar sayar, geçince biter', () {
    final s = CounterSettings(date: start, mode: CounterMode.until);
    final p = CounterParts.at(s, start.subtract(const Duration(days: 45, minutes: 2)));
    expect([p.days, p.hours, p.minutes], [45, 0, 2]);
    expect(p.finished, isFalse);
    expect(CounterParts.at(s, start.add(const Duration(seconds: 1))).finished, isTrue);
  });

  test('Telefondaki kopya JSON ile saklanıp geri okunur', () {
    final s = CounterSettings(date: start, mode: CounterMode.until, topText: 'Kavuşmamıza', bottomText: 'Kaldı',
        topEmoji: '❤️', bottomEmoji: '⏳', imagePath: '/x/y.jpg', imageUrl: '/api/mobile/counter/image?v=ab');
    final back = CounterSettings.fromJson(s.toJson())!;
    expect(back.date, start);
    expect(back.mode, CounterMode.until);
    expect(back.topText, 'Kavuşmamıza');
    expect(back.bottomEmoji, '⏳');
    expect(back.imagePath, '/x/y.jpg');
    expect(back.imageUrl, '/api/mobile/counter/image?v=ab');
  });

  test('Sunucuya UTC tarih ve tür adıyla gider, sunucudan yerel saate çevrilerek gelir', () {
    final s = CounterSettings(date: start, mode: CounterMode.until, topText: 'A', bottomText: 'B', topEmoji: '', bottomEmoji: '');
    final api = s.toApi();
    expect(api['mode'], 'Until');
    expect((api['date'] as String).endsWith('Z'), isTrue);

    final back = CounterSettings.fromApi({...api, 'image': '/api/mobile/counter/image?v=1', 'updatedAt': '2026-01-01T00:00:00Z'});
    expect(back.date, start);
    expect(back.mode, CounterMode.until);
    expect(back.topText, 'A');
    expect(back.imageUrl, '/api/mobile/counter/image?v=1');
    expect(back.imagePath, isNull);
  });

  test('Yeni seçilen fotoğrafın sunucu adresi yoktur; kaldırılınca ikisi de silinir', () {
    final saved = CounterSettings(date: start, imagePath: '/c/bg.img', imageUrl: '/api/mobile/counter/image?v=1');
    final picked = saved.copyWith(imagePath: '/c/pick.jpg');
    expect(picked.imageUrl, isNull);
    final removed = saved.copyWith(clearImage: true);
    expect([removed.imagePath, removed.imageUrl], [null, null]);
    // Yazı değişince fotoğraf aynen kalır.
    expect(saved.copyWith(topText: 'X').imageUrl, saved.imageUrl);
  });
}
