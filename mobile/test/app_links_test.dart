import 'package:bimektubum/state/app_links.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  const id = '3fa85f64-5717-4562-b3fc-2c963f66afa6';

  test('mektup bağlantısından mektup no çıkar', () {
    expect(AppLinks.letterIdFrom(Uri.parse('https://bimektubum.com/mektup/$id/yorum')), id);
    expect(AppLinks.letterIdFrom(Uri.parse('https://www.bimektubum.com/mektup/$id')), id);
    expect(AppLinks.letterIdFrom(Uri.parse('/mektup/$id/yorum')), id); // ilk rota olarak gelen adres
  });

  test('başka adresler ve geçersiz no yok sayılır', () {
    expect(AppLinks.letterIdFrom(Uri.parse('/')), isNull);
    expect(AppLinks.letterIdFrom(Uri.parse('https://bimektubum.com/mektup/abc/yorum')), isNull);
    expect(AppLinks.letterIdFrom(Uri.parse('https://bimektubum.com/mektuplarim')), isNull);
    expect(AppLinks.letterIdFrom(null), isNull);
  });
}
