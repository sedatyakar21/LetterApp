import 'dart:typed_data';

import 'package:bimektubum/api/api_client.dart';
import 'package:bimektubum/ui/photo_picking.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:image_picker/image_picker.dart';

XFile _file(String name, int size) => XFile.fromData(Uint8List(size), name: name, path: name);

void main() {
  test('uploads every selected photo in order and skips too large ones', () async {
    final uploaded = <String>[];
    final r = await uploadPhotos([_file('a.jpg', 10), _file('b.heic', 10), _file('c.png', 50), _file('d.webp', 10)], 20,
        (bytes, name) async => uploaded.add(name));
    expect(uploaded, ['a.jpg', 'b.heic.jpg', 'd.webp']);
    expect(r.added, 3);
    expect(r.tooLarge, 1);
  });

  test('stops at the first failed upload and keeps the ones already added', () async {
    var calls = 0;
    final r = await uploadPhotos([_file('a.jpg', 1), _file('b.jpg', 1), _file('c.jpg', 1)], 20, (bytes, name) async {
      if (++calls == 2) throw ApiException('En fazla 10 fotoğraf eklenebilir.');
    });
    expect(r.added, 1);
    expect(calls, 2);
    expect(r.message, 'Fotoğraf eklendi. En fazla 10 fotoğraf eklenebilir.');
  });

  test('message summarises the result', () {
    expect(const PhotoUploadResult(added: 3, tooLarge: 0, maxBytes: 15 * 1024 * 1024).message, '3 fotoğraf eklendi.');
    expect(const PhotoUploadResult(added: 0, tooLarge: 2, maxBytes: 15 * 1024 * 1024).message,
        '2 fotoğraf 15 MB sınırını aştığı için eklenmedi.');
    expect(const PhotoUploadResult(added: 0, tooLarge: 0, maxBytes: 1).message, 'Fotoğraf eklenmedi.');
  });
}
