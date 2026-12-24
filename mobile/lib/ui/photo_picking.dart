import 'dart:typed_data';

import 'package:image_picker/image_picker.dart';

import 'common.dart';

/// Baskı kalitesi için: 12 MP telefon fotoğrafı (4032 px) küçültülmez; daha büyükler 4032 px'e iner.
/// HEIC gibi biçimler JPEG'e çevrilir. Sunucu sınırı (15 MB) buna göre ayarlı.
const double photoMaxSide = 4032;
const int photoQuality = 95;

/// Galeriden birden çok (en fazla [remaining]) fotoğraf, kameradan tek fotoğraf seçer. Vazgeçilirse boş liste.
Future<List<XFile>> pickPhotos(ImageSource source, {required int remaining}) async {
  if (remaining <= 0) return const [];
  final picker = ImagePicker();
  if (source == ImageSource.gallery && remaining > 1) {
    final files = await picker.pickMultiImage(
        maxWidth: photoMaxSide, maxHeight: photoMaxSide, imageQuality: photoQuality, limit: remaining);
    // Bazı galeriler sınırı uygulamaz: fazlası alınmaz.
    return files.length > remaining ? files.sublist(0, remaining) : files;
  }
  final file = await picker.pickImage(source: source, maxWidth: photoMaxSide, maxHeight: photoMaxSide, imageQuality: photoQuality);
  return file == null ? const [] : [file];
}

/// Seçilen fotoğrafları sırayla yükler. Çok büyük olanlar atlanır; bir yükleme hata verirse kalanlar yüklenmez
/// ama o ana kadar eklenenler kalır.
Future<PhotoUploadResult> uploadPhotos(
    List<XFile> files, int maxBytes, Future<void> Function(Uint8List bytes, String name) upload) async {
  var added = 0;
  var tooLarge = 0;
  String? error;
  for (final file in files) {
    final bytes = await file.readAsBytes();
    if (bytes.length > maxBytes) {
      tooLarge++;
      continue;
    }
    try {
      await upload(bytes, photoFileName(file.name));
      added++;
    } catch (e) {
      error = errorText(e);
      break;
    }
  }
  return PhotoUploadResult(added: added, tooLarge: tooLarge, maxBytes: maxBytes, error: error);
}

/// Uzantısı JPG / PNG / WEBP olmayan (ör. HEIC'ten çevrilmiş) dosyaya .jpg eklenir.
String photoFileName(String name) =>
    RegExp(r'\.(jpe?g|png|webp)$', caseSensitive: false).hasMatch(name) ? name : '$name.jpg';

class PhotoUploadResult {
  const PhotoUploadResult({required this.added, required this.tooLarge, required this.maxBytes, this.error});

  final int added;
  final int tooLarge;
  final int maxBytes;
  final String? error;

  String get message {
    final parts = <String>[
      if (added == 1) 'Fotoğraf eklendi.' else if (added > 1) '$added fotoğraf eklendi.',
      if (tooLarge > 0)
        '${tooLarge == 1 ? 'Bir fotoğraf' : '$tooLarge fotoğraf'} ${maxBytes ~/ (1024 * 1024)} MB sınırını aştığı için eklenmedi.',
      ?error,
    ];
    return parts.isEmpty ? 'Fotoğraf eklenmedi.' : parts.join(' ');
  }
}
