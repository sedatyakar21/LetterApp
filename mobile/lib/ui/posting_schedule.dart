import 'package:intl/intl.dart';

/// Postaya veriliş ve tahmini teslim tarihleri. Sunucudaki PostingSchedule ve sitedeki hesapla aynı kural:
/// hafta içi son ödeme saatine (varsayılan 16:00, Türkiye saati; Yönetim → SEO'dan config ile gelir) kadar ödemesi
/// tamamlanan mektup aynı gün, sonrakiler bir sonraki iş günü postaya verilir; adrese aynı ilde 1, farklı ilde 2 iş günü
/// sonra ulaşır. Resmi tatiller hesaba katılmaz.
class PostingSchedule {
  static const defaultCutoffMinutes = 16 * 60;

  /// Son ödeme saati (gece yarısından itibaren dakika). Uygulama ayarları (/api/mobile/config) yüklenince güncellenir.
  static int cutoffMinutes = defaultCutoffMinutes;
  static const sameCityDeliveryDays = 1;
  static const otherCityDeliveryDays = 2;

  // Günler UTC DateTime olarak tutulur: telefonun yaz saati geçişleri gün farkını bozmasın.
  /// Türkiye saatiyle şimdi (UTC+3, yaz saati uygulanmıyor); telefonun saat diliminden bağımsız.
  static DateTime turkeyNow() {
    final u = DateTime.now().toUtc().add(const Duration(hours: 3));
    return DateTime.utc(u.year, u.month, u.day, u.hour, u.minute);
  }

  static DateTime today() {
    final n = turkeyNow();
    return DateTime.utc(n.year, n.month, n.day);
  }

  static bool _workday(DateTime d) => d.weekday != DateTime.saturday && d.weekday != DateTime.sunday;

  static DateTime _nextDay(DateTime d) => DateTime.utc(d.year, d.month, d.day + 1);

  /// Mektubun postaya verilebileceği en erken gün.
  static DateTime earliestPostingDate([DateTime? turkeyNowValue, int? cutoff]) {
    final now = turkeyNowValue ?? turkeyNow();
    var day = DateTime.utc(now.year, now.month, now.day);
    if (_workday(day) && now.hour * 60 + now.minute < (cutoff ?? cutoffMinutes)) return day;
    do {
      day = _nextDay(day);
    } while (!_workday(day));
    return day;
  }

  static int deliveryDays(String senderCity, String recipientCity) {
    final s = senderCity.trim().toLowerCase();
    return s.isNotEmpty && s == recipientCity.trim().toLowerCase() ? sameCityDeliveryDays : otherCityDeliveryDays;
  }

  /// Tahmini teslim günü: postaya verildiği günden [days] iş günü sonra.
  static DateTime estimatedDelivery(DateTime postingDate, int days) {
    var day = postingDate;
    for (var i = 0; i < days; i++) {
      do {
        day = _nextDay(day);
      } while (!_workday(day));
    }
    return day;
  }

  /// "Pazartesi, 7 Aralık 2026"
  static String longText(DateTime d) {
    final s = DateFormat('EEEE, d MMMM yyyy', 'tr_TR').format(d);
    return s.isEmpty ? s : s[0].toUpperCase() + s.substring(1);
  }

  /// Zarfa basılan biçim: "07/12/2026"
  static String envelopeText(DateTime d) => DateFormat('dd/MM/yyyy').format(d);
}
