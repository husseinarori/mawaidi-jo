import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';

class LiveAlertEvent {
  final int id;
  final String title;
  final String body;
  final String? bookingReference;
  final String eventType;
  final DateTime timestamp;

  const LiveAlertEvent({
    required this.id,
    required this.title,
    required this.body,
    this.bookingReference,
    required this.eventType,
    required this.timestamp,
  });
}

class LocalNotificationService {
  static const _androidChannelId = 'mawaidi_appointments_channel';
  static const _androidChannelName = 'تحديثات المواعيد والتذكيرات';
  static const _androidChannelDesc = 'إشعارات فورية عند تأكيد الموعد أو تعديله أو إلغائه';

  final FlutterLocalNotificationsPlugin _plugin = FlutterLocalNotificationsPlugin();
  final StreamController<LiveAlertEvent> _alertController =
      StreamController<LiveAlertEvent>.broadcast();

  bool _initialized = false;
  int _nextFallbackId = 1000;

  Stream<LiveAlertEvent> get liveAlertStream => _alertController.stream;

  Future<void> init() async {
    if (_initialized || kIsWeb) {
      _initialized = true;
      return;
    }

    try {
      const androidSettings = AndroidInitializationSettings('@mipmap/ic_launcher');
      const darwinSettings = DarwinInitializationSettings(
        requestAlertPermission: true,
        requestSoundPermission: true,
        requestBadgePermission: true,
        defaultPresentAlert: true,
        defaultPresentBanner: true,
        defaultPresentSound: true,
        defaultPresentBadge: true,
        defaultPresentList: true,
      );
      const initSettings = InitializationSettings(
        android: androidSettings,
        iOS: darwinSettings,
        macOS: darwinSettings,
      );

      await _plugin.initialize(initSettings);

      final androidImpl = _plugin
          .resolvePlatformSpecificImplementation<AndroidFlutterLocalNotificationsPlugin>();
      if (androidImpl != null) {
        const channel = AndroidNotificationChannel(
          _androidChannelId,
          _androidChannelName,
          description: _androidChannelDesc,
          importance: Importance.max,
          playSound: true,
          enableVibration: true,
        );
        await androidImpl.createNotificationChannel(channel);
        await androidImpl.requestNotificationsPermission();
      }
      _initialized = true;
    } on MissingPluginException {
      // Headless widget tests / unsupported targets fall back to in-app alert banner cleanly
      _initialized = true;
    } catch (_) {
      _initialized = true;
    }
  }

  Future<void> showAppointmentUpdate({
    int? id,
    required String title,
    required String body,
    String? bookingReference,
    String eventType = 'BookingUpdated',
  }) async {
    final safeId = id ?? (_nextFallbackId++);
    if (!_alertController.isClosed) {
      _alertController.add(
        LiveAlertEvent(
          id: safeId,
          title: title,
          body: body,
          bookingReference: bookingReference,
          eventType: eventType,
          timestamp: DateTime.now(),
        ),
      );
    }

    if (kIsWeb) return;
    if (!_initialized) await init();

    try {
      const androidDetails = AndroidNotificationDetails(
        _androidChannelId,
        _androidChannelName,
        channelDescription: _androidChannelDesc,
        importance: Importance.max,
        priority: Priority.high,
        visibility: NotificationVisibility.private,
        ticker: 'Mawaidi',
      );
      const darwinDetails = DarwinNotificationDetails(
        presentAlert: true,
        presentBanner: true,
        presentSound: true,
        presentBadge: true,
        presentList: true,
        interruptionLevel: InterruptionLevel.active,
      );
      const details = NotificationDetails(
        android: androidDetails,
        iOS: darwinDetails,
        macOS: darwinDetails,
      );
      await _plugin.show(
        safeId & 0x7FFFFFFF,
        title,
        body,
        details,
        payload: bookingReference,
      );
    } on MissingPluginException {
      // Ignore in test environments
    } on PlatformException {
      // Ignore native notification failures safely without blocking UX
    } catch (_) {}
  }

  void dispose() {
    if (!_alertController.isClosed) {
      _alertController.close();
    }
  }
}
