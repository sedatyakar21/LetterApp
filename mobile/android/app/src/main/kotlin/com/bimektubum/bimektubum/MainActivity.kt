package com.bimektubum.bimektubum

import android.app.NotificationChannel
import android.app.NotificationManager
import android.os.Build
import android.os.Bundle
import io.flutter.embedding.android.FlutterActivity

class MainActivity : FlutterActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        createNotificationChannel()
    }

    /** Anlık bildirim kanalı (Android 8+). Kimlik sunucudaki FcmOptions.AndroidChannelId ile aynı olmalı. */
    private fun createNotificationChannel() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return
        val channel = NotificationChannel("bimektubum", "Mektup bildirimleri", NotificationManager.IMPORTANCE_HIGH).apply {
            description = "Sipariş, postaya verilme, teslim ve MektupPuan bildirimleri"
        }
        getSystemService(NotificationManager::class.java).createNotificationChannel(channel)
    }
}
