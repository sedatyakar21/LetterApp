import 'package:bimektubum/api/models.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  test('sürümler sayısal karşılaştırılır', () {
    expect(AppUpdateInfo.compareVersions('1.1.1', '1.1.2'), lessThan(0));
    expect(AppUpdateInfo.compareVersions('1.2', '1.2.0'), 0);
    expect(AppUpdateInfo.compareVersions('1.10.0', '1.9.9'), greaterThan(0));
    expect(AppUpdateInfo.compareVersions('1.1.2+6', '1.1.2'), 0);
  });

  test('güncel ve en düşük sürüme göre uyarı', () {
    final info = AppUpdateInfo.fromJson({
      'android': {'latestVersion': '1.1.3', 'minVersion': '1.1.0', 'storeUrl': null},
      'ios': {'latestVersion': null, 'minVersion': null, 'storeUrl': null},
      'message': 'Yeni sürüm',
    });
    expect(info.need('1.0.9', isIos: false), UpdateNeed.required);
    expect(info.need('1.1.2', isIos: false), UpdateNeed.optional);
    expect(info.need('1.1.3', isIos: false), UpdateNeed.none);
    expect(info.need('1.0.0', isIos: true), UpdateNeed.none);
    expect(info.message, 'Yeni sürüm');
  });
}
