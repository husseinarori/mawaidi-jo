import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:timezone/data/latest.dart' as tz_data;
import 'package:timezone/timezone.dart' as tz;
import '../../core/utils/reminder_utils.dart';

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

  static const _reminderChannelId = 'mawaidi_reminders_channel';
  static const _reminderChannelName = 'تذكيرات المواعيد';
  static const _reminderChannelDesc = 'تنبيهات مجدولة قبل موعد الزيارة في العيادة';

  final FlutterLocalNotificationsPlugin _plugin = FlutterLocalNotificationsPlugin();
  final StreamController<LiveAlertEvent> _alertController =
      StreamController<LiveAlertEvent>.broadcast();

  bool _initialized = false;
  bool _timezonesInitialized = false;
  int _nextFallbackId = 1000;

  Stream<LiveAlertEvent> get liveAlertStream => _alertController.stream;

  void _ensureTimezonesInitialized() {
    if (_timezonesInitialized) return;
    tz_data.initializeTimeZones();
    try {
      tz.setLocalLocation(tz.getLocation('Asia/Amman'));
    } catch (_) {
      // Retain default local/UTC location if lookup fails on an unusual platform
    }
    _timezonesInitialized = true;
  }

  Future<void> init() async {
    _ensureTimezonesInitialized();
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
        const reminderChannel = AndroidNotificationChannel(
          _reminderChannelId,
          _reminderChannelName,
          description: _reminderChannelDesc,
          importance: Importance.high,
          playSound: true,
          enableVibration: true,
        );
        await androidImpl.createNotificationChannel(channel);
        await androidImpl.createNotificationChannel(reminderChannel);
        await androidImpl.requestNotificationsPermission();
      }

      final iosImpl = _plugin
          .resolvePlatformSpecificImplementation<IOSFlutterLocalNotificationsPlugin>();
      if (iosImpl != null) {
        await iosImpl.requestPermissions(alert: true, badge: true, sound: true);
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

  Future<void> scheduleAppointmentReminder({
    required int appointmentId,
    required DateTime triggerAt,
    required String title,
    required String body,
    String? bookingReference,
  }) async {
    if (kIsWeb) return;
    if (!_initialized) await init();
    _ensureTimezonesInitialized();

    final notifId = ReminderUtils.reminderNotificationId(appointmentId);
    await cancelAppointmentReminder(appointmentId);

    final scheduledTz = tz.TZDateTime(
      tz.local,
      triggerAt.year,
      triggerAt.month,
      triggerAt.day,
      triggerAt.hour,
      triggerAt.minute,
      triggerAt.second,
    );
    if (!scheduledTz.isAfter(tz.TZDateTime.now(tz.local))) {
      return;
    }

    const androidDetails = AndroidNotificationDetails(
      _reminderChannelId,
      _reminderChannelName,
      channelDescription: _reminderChannelDesc,
      importance: Importance.high,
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
      interruptionLevel: InterruptionLevel.timeSensitive,
    );
    const details = NotificationDetails(
      android: androidDetails,
      iOS: darwinDetails,
      macOS: darwinDetails,
    );

    try {
      var mode = AndroidScheduleMode.inexactAllowWhileIdle;
      if (defaultTargetPlatform == TargetPlatform.android) {
        final androidImpl = _plugin
            .resolvePlatformSpecificImplementation<AndroidFlutterLocalNotificationsPlugin>();
        final canExact = await androidImpl?.canScheduleExactNotifications() ?? false;
        mode = canExact
            ? AndroidScheduleMode.exactAllowWhileIdle
            : AndroidScheduleMode.inexactAllowWhileIdle;
      }

      try {
        await _plugin.zonedSchedule(
          notifId,
          title,
          body,
          scheduledTz,
          details,
          androidScheduleMode: mode,
          payload: bookingReference,
        );
      } on PlatformException {
        if (mode != AndroidScheduleMode.inexactAllowWhileIdle) {
          await _plugin.zonedSchedule(
            notifId,
            title,
            body,
            scheduledTz,
            details,
            androidScheduleMode: AndroidScheduleMode.inexactAllowWhileIdle,
            payload: bookingReference,
          );
        }
      }
    } on MissingPluginException {
      // Ignore in headless test environments
    } on PlatformException {
      // Ignore native scheduling failures gracefully
    } catch (_) {}
  }

  Future<void> cancelAppointmentReminder(int appointmentId) async {
    if (kIsWeb) return;
    if (!_initialized) await init();
    try {
      await _plugin.cancel(ReminderUtils.reminderNotificationId(appointmentId));
    } on MissingPluginException {
      // Ignore in headless test environments
    } on PlatformException {
      // Ignore native errors safely
    } catch (_) {}
  }

  Future<bool> requestExactAlarmPermissionIfNeeded() async {
    if (kIsWeb || defaultTargetPlatform != TargetPlatform.android) return true;
    if (!_initialized) await init();
    try {
      final androidImpl = _plugin
          .resolvePlatformSpecificImplementation<AndroidFlutterLocalNotificationsPlugin>();
      if (androidImpl == null) return true;
      final alreadyGranted = await androidImpl.canScheduleExactNotifications() ?? false;
      if (alreadyGranted) return true;
      return await androidImpl.requestExactAlarmsPermission() ?? false;
    } on MissingPluginException {
      return false;
    } on PlatformException {
      return false;
    } catch (_) {
      return false;
    }
  }

  void dispose() {
    if (!_alertController.isClosed) {
      _alertController.close();
    }
  }
}
