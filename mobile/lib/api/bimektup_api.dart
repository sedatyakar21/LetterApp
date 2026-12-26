import 'api_client.dart';
import 'models.dart';

/// /api/mobile uç noktalarının tipli karşılıkları.
class BiMektupApi {
  BiMektupApi(this.client);
  final ApiClient client;

  // ---------------- Hesap ----------------

  Future<void> login(String email, String password) async =>
      client.saveTokens(await client.post('/api/mobile/auth/login', {'email': email, 'password': password}));

  /// E-postaya onay kodu gönderir; üyelik [confirmRegistration] ile kod girilince oluşur.
  Future<PendingRegistration> register({
    required String fullName,
    required String email,
    required String phone,
    required String password,
    required String? channel,
    String? referralCode,
    DateTime? birthDate,
    required bool acceptTerms,
    required bool acceptPrivacyPolicy,
  }) async =>
      PendingRegistration.fromJson(await client.post('/api/mobile/auth/register', {
        'fullName': fullName,
        'email': email,
        'phone': phone,
        'password': password,
        'channel': channel,
        'referralCode': referralCode,
        'birthDate': birthDate == null ? null : _date(birthDate),
        'acceptTerms': acceptTerms,
        // KVKK Aydınlatma Metni için onay kutusu yok (bilgilendirme metni gösterilir); sunucu bu alanı istemez.
        'acceptPrivacyPolicy': acceptPrivacyPolicy,
      }));

  Future<void> confirmRegistration(String id, String code) async =>
      client.saveTokens(await client.post('/api/mobile/auth/register/confirm', {'id': id, 'code': code}));

  /// Yeni kod gönderir; önceki kod ve kimlik geçersizleşir. [byEmail]: WhatsApp kodu gelmediyse e-postaya gönderilir.
  Future<PendingRegistration> resendRegistrationCode(String id, {bool byEmail = false}) async =>
      PendingRegistration.fromJson(
          await client.post('/api/mobile/auth/register/resend', {'id': id, if (byEmail) 'byEmail': true}));

  // ---------------- Şifremi unuttum ----------------

  Future<PasswordResetOptions> passwordResetOptions() async =>
      PasswordResetOptions.fromJson(await client.get('/api/mobile/auth/password-reset/options'));

  /// [method]: 'Email' (bağlantı e-postayla gelir, sitede açılır) veya 'Sms' (kod uygulamada girilir). Bilgi mesajı döner.
  Future<String> requestPasswordReset(String email, String method) async {
    final j = await client.post('/api/mobile/auth/password-reset/request', {'email': email, 'method': method});
    return (j as Map<String, dynamic>)['message'] as String;
  }

  Future<String> confirmPasswordReset(String email, String code, String newPassword) async {
    final j = await client.post('/api/mobile/auth/password-reset/confirm',
        {'email': email, 'code': code, 'newPassword': newPassword});
    return (j as Map<String, dynamic>)['message'] as String;
  }

  Future<AppSettings> config() async => AppSettings.fromJson(await client.get('/api/mobile/config'));

  Future<Locations> locations() async => Locations.fromJson(await client.get('/api/mobile/locations') as List);

  Future<List<PrisonOption>> prisons(String city) async =>
      (await client.get('/api/mobile/prisons', query: {'city': city}) as List).map((e) => PrisonOption.fromJson(e)).toList();

  Future<Me> me() async => Me.fromJson(await client.get('/api/mobile/me'));

  Future<void> setBirthDate(DateTime date) => client.post('/api/mobile/me/birth-date', {'birthDate': _date(date)});

  /// Yeni e-postaya / telefona onay kodu gönderir (şifreli hesaplarda mevcut şifre zorunlu).
  Future<PendingContactChange> requestEmailChange(String email, String? currentPassword) async => PendingContactChange.fromJson(
      await client.post('/api/mobile/me/email', {'email': email, 'currentPassword': currentPassword}));

  Future<PendingContactChange> requestPhoneChange(String phone, String? currentPassword) async => PendingContactChange.fromJson(
      await client.post('/api/mobile/me/phone', {'phone': phone, 'currentPassword': currentPassword}));

  /// [kind]: 'email' / 'phone'. Kod doğruysa değişiklik uygulanır.
  Future<Me> confirmContactChange(String kind, String code) async =>
      Me.fromJson(await client.post('/api/mobile/me/$kind/confirm', {'code': code}));

  Future<Me> cancelContactChange(String kind) async => Me.fromJson(await client.post('/api/mobile/me/$kind/cancel', {}));

  /// Şifre değiştirir (Google ile açılmış hesapta [currentPassword] null: ilk şifre belirlenir). Diğer cihazlardaki
  /// oturumlar kapanır; bu cihazın oturumu sunucunun döndürdüğü yeni token ile sürer.
  Future<void> changePassword(String? currentPassword, String newPassword) async => client.saveTokens(
      await client.post('/api/mobile/me/password', {'currentPassword': currentPassword, 'newPassword': newPassword}));

  /// Hesap silme bilgisi: şifre gerekir mi, engelleyen sipariş var mı.
  Future<AccountDeletionInfo> accountDeletionInfo() async =>
      AccountDeletionInfo.fromJson(await client.get('/api/mobile/me/deletion'));

  /// Hesabı kalıcı olarak siler (şifreli hesapta [password], Google hesabında [confirmWord] "SİL").
  Future<void> deleteAccount({String? password, String? confirmWord}) =>
      client.post('/api/mobile/me/delete', {'password': password, 'confirmWord': confirmWord});

  Future<PointsInfo> points() async => PointsInfo.fromJson(await client.get('/api/mobile/me/points'));

  // ---------------- Mektuplar ----------------

  Future<List<LetterSummary>> letters() async =>
      (await client.get('/api/mobile/letters') as List).map((e) => LetterSummary.fromJson(e)).toList();

  /// Bu türdeki (Inmate / Soldier) son mektubun alıcı ve gönderen bilgileri; yoksa null.
  Future<LetterDraft?> prefill(String type) async {
    final j = await client.get('/api/mobile/letters/prefill', query: {'type': type});
    return j == null ? null : LetterDraft.fromPrefill(j as Map<String, dynamic>);
  }

  /// Fotoğraf eklerken gösterilen "X al Y öde" kampanyası; yoksa null.
  Future<PhotoBundleOffer?> photoBundle() async {
    final j = await client.get('/api/mobile/letters/photo-bundle');
    return j == null ? null : PhotoBundleOffer.fromJson(j as Map<String, dynamic>);
  }

  Future<Letter> letter(String id) async => Letter.fromJson(await client.get('/api/mobile/letters/$id'));

  Future<Letter> saveLetter(String? id, LetterDraft draft) async => Letter.fromJson(id == null
      ? await client.post('/api/mobile/letters', draft.toJson())
      : await client.put('/api/mobile/letters/$id', draft.toJson()));

  Future<void> deleteLetter(String id) => client.delete('/api/mobile/letters/$id');

  Future<Letter> cancelLetter(String id) async => Letter.fromJson(await client.post('/api/mobile/letters/$id/cancel'));

  /// Cezaevi alıcısında [inmate] verilirse baba adı ve koğuş da güncellenir (boş değer siler).
  Future<Letter> changeAddress(String id, Address a, {({String fatherName, String ward})? inmate}) async =>
      Letter.fromJson(await client.put('/api/mobile/letters/$id/address', {
        ...a.toJson(),
        if (inmate != null) ...{'inmateFields': true, 'fatherName': inmate.fatherName, 'ward': inmate.ward},
      }));

  Future<Letter> addPhoto(String id, List<int> bytes, String fileName) async =>
      Letter.fromJson(await client.upload('/api/mobile/letters/$id/photos', bytes, fileName));

  Future<Letter> removePhoto(String id, String photoId) async =>
      Letter.fromJson(await client.delete('/api/mobile/letters/$id/photos/$photoId'));

  Future<Letter> addDocument(String id, List<int> bytes, String fileName) async => Letter.fromJson(
      await client.upload('/api/mobile/letters/$id/documents', bytes, fileName, field: 'document'));

  Future<Letter> removeDocument(String id, String documentId) async =>
      Letter.fromJson(await client.delete('/api/mobile/letters/$id/documents/$documentId'));

  /// Faturayı telefonun tarayıcısında / PDF görüntüleyicisinde açmak için kısa süreli bağlantı (tam adres).
  Future<String> invoiceLink(String id, String invoiceId) async {
    final j = await client.post('/api/mobile/letters/$id/invoices/$invoiceId/link') as Map<String, dynamic>;
    return client.absolute(j['url'] as String);
  }

  Future<Letter> review(String id, int rating, String comment) async =>
      Letter.fromJson(await client.post('/api/mobile/letters/$id/review', {'rating': rating, 'comment': comment}));

  // ---------------- Ödeme ----------------

  Future<Quote> quote(String id, {required String method, required bool usePoints, String? coupon}) async =>
      Quote.fromJson(await client.get('/api/mobile/letters/$id/quote',
          query: {'method': method, 'usePoints': '$usePoints', 'coupon': coupon}));

  /// [confirmations]: işaretlenen sipariş onaylarının kimlikleri (sunucu eksikse ödemeyi başlatmaz).
  Future<PayResult> pay(String id,
          {required String method, required bool usePoints, String? coupon, List<String>? confirmations = const []}) async =>
      // confirmations null: onaylar bu siparişte zaten kaydedildi (ör. havaleden vazgeçip başka yöntemle ödeme);
      // gönderilmez, sunucu mektuptaki son onayı geçerli sayar.
      PayResult.fromJson(await client.post('/api/mobile/letters/$id/pay', {
        'method': method,
        'usePoints': usePoints,
        'coupon': coupon,
        'confirmations': ?confirmations,
      }));

  Future<Letter> abandonPayment(String id) async =>
      Letter.fromJson(await client.post('/api/mobile/letters/$id/pay/abandon'));

  Future<PaymentState> paymentStatus(String oid) async =>
      PaymentState.fromJson(await client.get('/api/mobile/letters/payments/${Uri.encodeComponent(oid)}'));

  Future<PaymentState> simulatePayment(String oid, bool success) async => PaymentState.fromJson(
      await client.post('/api/mobile/letters/payments/${Uri.encodeComponent(oid)}/simulate', {'success': success}));

  // ---------------- Herkese açık ----------------

  Future<List<CampaignCard>> campaigns() async =>
      (await client.get('/api/mobile/campaigns') as List).map((e) => CampaignCard.fromJson(e)).toList();

  Future<CampaignCard> campaign(String slug) async =>
      CampaignCard.fromJson(await client.get('/api/mobile/campaigns/${Uri.encodeComponent(slug)}'));

  Future<ReviewPage> reviews({int page = 1}) async =>
      ReviewPage.fromJson(await client.get('/api/mobile/reviews', query: {'page': '$page'}));

  Future<Tracking> track(String code) async =>
      Tracking.fromJson(await client.get('/api/mobile/tracking/${Uri.encodeComponent(code.trim())}'));

  static String _date(DateTime d) =>
      '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';
}
