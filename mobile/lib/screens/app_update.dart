import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';

import '../api/models.dart';
import '../state/session.dart';
import '../ui/common.dart';
import '../ui/theme.dart';

/// Mağaza sayfasını açar (Yönetim → SEO'daki bağlantı; Android'de girilmemişse paket adından).
Future<void> openStore(BuildContext context) async {
  final url = AppScope.read(context).storeUrl;
  final messenger = ScaffoldMessenger.maybeOf(context);
  if (url == null || !await launchUrl(Uri.parse(url), mode: LaunchMode.externalApplication)) {
    messenger?.showSnackBar(const SnackBar(content: Text('Mağaza açılamadı. Lütfen uygulamayı mağazadan güncelleyin.')));
  }
}

/// Uygulama, panelde girilen en düşük sürümden eskiyse: güncellemeden devam edilemez.
class ForcedUpdateScreen extends StatelessWidget {
  const ForcedUpdateScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final session = AppScope.of(context);
    final message = session.settings?.appUpdate?.message ?? '';
    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(28),
            child: Column(mainAxisSize: MainAxisSize.min, children: [
              const BrandWordmark(size: 30),
              const SizedBox(height: 28),
              Icon(Icons.system_update, size: 56, color: Brand.burgundy),
              const SizedBox(height: 16),
              Text('Güncelleme gerekli',
                  style: Theme.of(context).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700),
                  textAlign: TextAlign.center),
              const SizedBox(height: 12),
              Text(message, textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodyLarge),
              if (session.appVersion != null) ...[
                const SizedBox(height: 8),
                Text('Yüklü sürüm: ${session.appVersion}',
                    style: Theme.of(context).textTheme.bodySmall?.copyWith(color: Brand.muted)),
              ],
              const SizedBox(height: 24),
              if (session.storeUrl != null)
                FilledButton.icon(
                  onPressed: () => openStore(context),
                  icon: const Icon(Icons.download),
                  label: const Text('Güncelle'),
                )
              else
                Text('Lütfen uygulamayı mağazadan güncelleyin.', textAlign: TextAlign.center,
                    style: Theme.of(context).textTheme.bodyMedium),
            ]),
          ),
        ),
      ),
    );
  }
}

/// Uygulama, paneldeki güncel sürümden eskiyse açılışta bir kez "Güncelle / Sonra" uyarısı gösterir.
class UpdatePrompt extends StatefulWidget {
  const UpdatePrompt({super.key, required this.child});
  final Widget child;

  /// Uyarı her açılışta (uygulama süreci başına) en fazla bir kez gösterilir.
  static bool shown = false;

  @override
  State<UpdatePrompt> createState() => _UpdatePromptState();
}

class _UpdatePromptState extends State<UpdatePrompt> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _maybeShow());
  }

  Future<void> _maybeShow() async {
    if (!mounted || UpdatePrompt.shown) return;
    final session = AppScope.read(context);
    if (session.updateNeed != UpdateNeed.optional) return;
    UpdatePrompt.shown = true;
    final message = session.settings?.appUpdate?.message ?? '';
    final update = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        icon: Icon(Icons.system_update, color: Brand.burgundy),
        title: const Text('Yeni sürüm var'),
        content: Text(message),
        actions: [
          TextButton(onPressed: () => Navigator.pop(ctx, false), child: const Text('Sonra')),
          if (session.storeUrl != null)
            FilledButton(onPressed: () => Navigator.pop(ctx, true), child: const Text('Güncelle')),
        ],
      ),
    );
    if (update == true && mounted) await openStore(context);
  }

  @override
  Widget build(BuildContext context) => widget.child;
}
