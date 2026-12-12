import 'package:bimektubum/ui/posting_schedule.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  tearDown(() => PostingSchedule.cutoffMinutes = PostingSchedule.defaultCutoffMinutes);

  test('varsayılan 16:00: öncesi aynı gün, sonrası ertesi iş günü', () {
    expect(PostingSchedule.earliestPostingDate(DateTime.utc(2026, 12, 7, 15, 59)), DateTime.utc(2026, 12, 7));
    expect(PostingSchedule.earliestPostingDate(DateTime.utc(2026, 12, 7, 16, 0)), DateTime.utc(2026, 12, 8));
    expect(PostingSchedule.earliestPostingDate(DateTime.utc(2026, 12, 11, 17, 0)), DateTime.utc(2026, 12, 14)); // Cuma → Pazartesi
  });

  test('panelden gelen son ödeme saati (dakika hassasiyetiyle) kullanılır', () {
    PostingSchedule.cutoffMinutes = 14 * 60 + 30;
    expect(PostingSchedule.earliestPostingDate(DateTime.utc(2026, 12, 7, 14, 29)), DateTime.utc(2026, 12, 7));
    expect(PostingSchedule.earliestPostingDate(DateTime.utc(2026, 12, 7, 14, 30)), DateTime.utc(2026, 12, 8));
  });
}
