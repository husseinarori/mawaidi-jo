/* ==========================================================================
   Mawaidi JO — Shared UI Primitives, Status Mapping, Charts & Bilingual i18n
   ========================================================================== */

(function (global) {
  "use strict";

  const I18N = {
    ar: {
      brandName: "مواعيدي الأردن",
      brandSub: "بوابة إدارة العيادات",
      breadcrumbPortal: "بوابة العيادة",
      showcasePill: "منصة الرعاية الصحية الموثوقة في الأردن",
      showcaseTitle: "إدارة ذكية لمواعيد عيادتك بلحظات",
      showcaseDesc: "نظام متكامل يربط الحجوزات الفورية، تنظيم جدول الأطباء، والتحكم بالسعة الساعية بواجهة عربية احترافية.",
      feat1: "مزامنة لحظية وآمنة مع تطبيق المرضى والموقع",
      feat2: "حماية تلقائية من التعارض وتجاوز الطاقة الاستيعابية",
      feat3: "سجل تدقيق كامل لكل تغيير في حالة الموعد",
      loginTitle: "تسجيل دخول العيادة",
      loginSubtitle: "أدخل اسم المستخدم أو البريد الإلكتروني أو رمز العيادة وكلمة المرور",
      clinicCodeLabel: "اسم المستخدم / رمز العيادة",
      clinicCodePh: "مثال: owner@clinic.jo أو CLN-101",
      passwordLabel: "كلمة المرور",
      passwordPh: "أدخل كلمة المرور",
      loginBtn: "دخول إلى البوابة",
      loggingIn: "جاري التحقق...",
      loginRequiredErr: "يرجى إدخال اسم المستخدم (أو رمز العيادة) وكلمة المرور",
      loginFailed: "تعذر تسجيل الدخول، يرجى التحقق من البيانات",
      roleOwner: "مدير العيادة",
      roleReceptionist: "سكرتير",
      roleRecOption: "سكرتير (إدارة المواعيد فقط)",
      roleOwnerOption: "مدير عيادة",
      navOverview: "نظرة عامة",
      navOperations: "العمليات اليومية",
      navResources: "الكادر الطبي",
      navConfig: "الإعدادات",
      tabDashboard: "لوحة المتابعة",
      tabAppts: "إدارة المواعيد",
      tabCalendar: "التقويم",
      tabDoctors: "إدارة الأطباء وجداول الدوام",
      tabDoctorsReadOnly: "الأطباء وجداول الدوام",
      tabStaff: "إدارة الموظفين والصلاحيات",
      tabBlocked: "المرضى المحظورون",
      tabManual: "حجز يدوي",
      tabSettings: "إعدادات العيادة",
      subDashboard: "ملخص الأداء، مؤشرات اليوم، اتجاهات الحجز والنشاط المباشر",
      subAppts: "بحث متقدم، فلاتر، ترقيم صفحات، وإدارة دورة حياة المواعيد",
      subCalendar: "عرض يومي وأسبوعي وشهري للمواعيد حسب الطبيب والحالة",
      subDoctors: "إضافة الأطباء، تعديل البيانات، تفعيل/تعطيل، وإدارة جدول الدوام الأسبوعي والإجازات",
      subDoctorsReadOnly: "عرض الأطباء وجداول الدوام وأيام الإجازة المعتمدة للعيادة (للقراءة فقط)",
      subStaff: "إنشاء حسابات السكرتيرة / الاستقبال وإدارة صلاحيات الوصول وتفعيل الحسابات",
      subBlocked: "إدارة قائمة أرقام الهواتف المحظورة من الحجز في العيادة",
      subManual: "تسجيل حجز حضوري أو هاتفي فوري مع فحص التوفر",
      subSettings: "تخصيص القبول التلقائي، الموقع، والربط الخارجي",
      headerSearchPh: "بحث برقم المرجع أو الهاتف...",
      notificationsTitle: "التنبيهات والنشاط الأخير",
      noNotifications: "لا توجد تنبيهات جديدة حالياً",
      liveSync: "مزامنة مباشرة",
      quickManualBtn: "+ حجز يدوي",
      signOut: "تسجيل خروج",
      statTotalAll: "إجمالي المواعيد",
      statTodayTotal: "مواعيد اليوم",
      statPending: "بانتظار التأكيد",
      statConfirmed: "مواعيد مؤكدة",
      statCompleted: "مواعيد مكتملة",
      statCancelled: "ملغاة / مرفوضة",
      statTotalAllMeta: "جميع السجلات المسجلة",
      statTodayMeta: "جدول اليوم الفعلي",
      statPendingMeta: "تتطلب قرار العيادة",
      statConfirmedMeta: "جاهزة للاستقبال",
      statCompletedMeta: "زيارات منجزة",
      statCancelledMeta: "إلغاء أو رفض",
      autoApproveOn: "القبول التلقائي: مفعّل",
      autoApproveOff: "القبول التلقائي: يدوي",
      quickActionsTitle: "إجراءات سريعة",
      reviewPendingBtn: "مراجعة المعلّقة",
      openCalendarBtn: "فتح التقويم",
      trendsTitle: "اتجاهات المواعيد (14 يوماً)",
      trendsSub: "توزيع الحجوزات اليومية الفعلي من قاعدة البيانات",
      legendTotal: "الإجمالي",
      legendConfirmed: "مؤكد / مكتمل",
      legendCancelled: "ملغي / مرفوض",
      doctorsOverviewTitle: "نظرة عامة على الأطباء",
      doctorsOverviewSub: "أحمال اليوم وإجمالي المواعيد لكل طبيب",
      upcomingTitle: "المواعيد القادمة",
      upcomingSub: "أقرب الحجوزات النشطة المرتبة زمنياً",
      recentTitle: "أحدث الحجوزات",
      recentSub: "آخر المواعيد المسجلة عبر البوابة والتطبيق",
      dailyActivityTitle: "سجل النشاط اليومي",
      dailyActivitySub: "أحدث انتقالات الحالة في سجل التدقيق",
      viewAllAppts: "كل المواعيد",
      searchLabel: "بحث",
      searchApptsPh: "اسم المريض، الهاتف، المرجع...",
      dateFromLabel: "من تاريخ",
      dateToLabel: "إلى تاريخ",
      doctorFilterLabel: "الطبيب",
      allDoctors: "كل الأطباء",
      filterStatusLabel: "الحالة",
      filterAllStatuses: "كل الحالات",
      sortLabel: "الترتيب",
      sortDateDesc: "التاريخ: الأحدث أولاً",
      sortDateAsc: "التاريخ: الأقرب أولاً",
      sortPatientAsc: "اسم المريض (أ-ي)",
      resetFiltersBtn: "إعادة ضبط",
      refreshBtn: "تحديث",
      thRef: "المرجع",
      thPatient: "المريض",
      thDoctor: "الطبيب",
      thService: "الخدمة / التخصص",
      thDate: "التاريخ",
      thTime: "الوقت",
      thStatus: "الحالة",
      thSource: "المصدر",
      thActions: "الإجراءات",
      srcManual: "حجز عيادة يدوي",
      srcOnline: "حجز إلكتروني",
      checkedInBadge: "تم الوصول",
      btnView: "تفاصيل",
      btnApprove: "قبول",
      btnReject: "رفض",
      btnPropose: "موعد بديل",
      btnReschedule: "تعديل الوقت",
      btnCheckIn: "تسجيل وصول",
      btnComplete: "إكمال",
      btnCancel: "إلغاء",
      btnNoShow: "لم يحضر",
      pagePrev: "السابق",
      pageNext: "التالي",
      showingLabel: "عرض",
      ofLabel: "من",
      emptyTitle: "لا توجد مواعيد مطابقة",
      emptyDesc: "جرّب تعديل الفلاتر أو نطاق التاريخ، أو أضف حجزاً يدوياً جديداً.",
      emptyActivity: "لا يوجد نشاط مسجل بعد",
      errorTitle: "تعذر تحميل البيانات",
      errorDesc: "حدث خطأ أثناء الاتصال بالخادم. يرجى المحاولة مرة أخرى.",
      retryBtn: "إعادة المحاولة",
      detailsTitle: "تفاصيل الموعد",
      detailsPatientInfo: "بيانات المريض",
      detailsDoctorService: "الطبيب والخدمة",
      detailsScheduleInfo: "التاريخ والوقت",
      detailsIntegration: "المصدر وحالة التكامل",
      detailsExternalRef: "المرجع الخارجي",
      detailsDecisionNote: "ملاحظة القرار",
      detailsPatientNotes: "ملاحظات المريض",
      detailsHistoryTitle: "سجل تغييرات الحالة (Audit History)",
      detailsNoHistory: "لا توجد انتقالات مسجلة لهذا الموعد بعد",
      detailsWebhooksTitle: "سجل إشعارات التكامل (Webhooks)",
      calDay: "يومي",
      calWeek: "أسبوعي",
      calMonth: "شهري",
      calToday: "اليوم",
      calAddSlot: "+ حجز في هذا الوقت",
      manualTitle: "إضافة حجز يدوي (هاتفي / حضوري)",
      manualDoctor: "الطبيب",
      manualPatientName: "اسم المريض",
      manualPatientNamePh: "الاسم الكامل للمريض",
      manualPhone: "رقم الهاتف",
      manualPhonePh: "0790000000",
      manualVisitType: "نوع الزيارة",
      visitNew: "كشف جديد",
      visitFollowUp: "مراجعة",
      manualDate: "تاريخ الموعد",
      manualTime: "وقت البداية (HH:mm)",
      manualNotes: "ملاحظات",
      manualNotesPh: "ملاحظات إضافية (اختياري)",
      manualSubmit: "تأكيد وإضافة الحجز",
      settingsTitle: "إعدادات العيادة والربط",
      settingsAutoLabel: "تأكيد الحجوزات تلقائياً (Auto-Approve)",
      settingsAutoHint: "عند التفعيل يتم تأكيد حجوزات المرضى المتاحة فوراً دون انتظار موافقة يدوية.",
      settingsMapsLabel: "رابط الموقع على Google Maps",
      settingsWebhookLabel: "رابط Webhook للربط الخارجي",
      settingsMaxPerHourLabel: "الحد الأقصى للمواعيد في الساعة (1–12)",
      settingsMaxPerHourHint: "يتحكم بالطاقة الاستيعابية الساعية القصوى عند توزيع الحجوزات.",
      settingsSave: "حفظ الإعدادات",
      changePasswordBtn: "تغيير كلمة المرور",
      changePasswordTitle: "تغيير كلمة المرور",
      currentPasswordLabel: "كلمة المرور الحالية *",
      newPasswordLabel: "كلمة المرور الجديدة *",
      confirmPasswordLabel: "تأكيد كلمة المرور الجديدة *",
      passwordMismatchErr: "كلمة المرور الجديدة وتأكيدها غير متطابقين",
      logoutAllBtn: "خروج من جميع الأجهزة",
      proposeModalTitle: "اقتراح موعد بديل للمريض",
      proposeDate: "التاريخ المقترح",
      proposeTime: "الوقت المقترح",
      proposeNote: "ملاحظة للمريض",
      proposeNotePh: "مثال: يتوفر موعد بديل في هذا التوقيت",
      proposeCancel: "إلغاء",
      proposeSend: "إرسال الاقتراح",
      rejectModalTitle: "سبب رفض الموعد",
      rejectReasonLabel: "سبب الرفض (اختياري ويظهر للمريض)",
      rejectReasonPh: "مثال: الطبيب غير متاح في هذه الفترة",
      rejectConfirm: "تأكيد الرفض",
      rescheduleModalTitle: "تعديل موعد الحجز",
      rescheduleDate: "التاريخ الجديد",
      rescheduleTime: "الوقت الجديد",
      rescheduleNote: "سبب التعديل (اختياري)",
      rescheduleConfirm: "حفظ الموعد الجديد",
      cancelModalTitle: "تأكيد إلغاء الموعد من العيادة",
      cancelReasonLabel: "سبب الإلغاء (اختياري)",
      cancelConfirm: "تأكيد الإلغاء",
      addDoctorBtn: "+ إضافة طبيب جديد",
      editDoctorBtn: "تعديل البيانات",
      scheduleLeavesBtn: "ضبط الدوام والإجازات",
      activateBtn: "تفعيل",
      deactivateBtn: "إيقاف",
      docActiveLabel: "حالة الطبيب (نشط ومتاح للحجز)",
      docActiveHint: "عند التعطيل لن يظهر الطبيب للمرضى للحجز",
      statusActive: "نشط",
      statusInactive: "متوقف",
      docModalAddTitle: "إضافة طبيب جديد للعيادة",
      docModalEditTitle: "تعديل بيانات الطبيب",
      docNameLabel: "اسم الطبيب بالكامل *",
      docNamePh: "مثال: د. أحمد خالد العمري",
      docTitleLabel: "اللقب الطبي / الوصف المختصر",
      docTitlePh: "مثال: استشاري أمراض القلب والشرايين",
      docSpecialtyLabel: "التخصص الطبي *",
      docFeeLabel: "سعر الكشفية (د.أ) *",
      docDurationLabel: "مدة الموعد (دقيقة) *",
      docExpLabel: "سنوات الخبرة",
      docPhotoLabel: "الصورة الشخصية للطبيب (اختياري)",
      docPhotoPickBtn: "اختيار / التقاط صورة من الهاتف",
      docPhotoRemoveBtn: "إزالة الصورة",
      docPhotoUploading: "جاري رفع الصورة...",
      docPhotoUploaded: "تم رفع الصورة الشخصية بنجاح",
      docPhotoHint: "JPG, PNG, WEBP — الحد الأقصى 5 ميجابايت",
      docBioLabel: "نبذة تعريفية للطبيب",
      docBioPh: "نبذة موجزة تظهر للمرضى في التطبيق...",
      saveChangesBtn: "حفظ التغييرات",
      saveDoctorBtn: "حفظ الطبيب",
      schedModalTitle: "إدارة جدول الدوام والإجازات",
      weeklyScheduleTitle: "جدول العمل الأسبوعي (7 أيام)",
      workingDayLabel: "يوم عمل",
      startTimeLabel: "بداية الدوام",
      endTimeLabel: "نهاية الدوام",
      breakStartLabel: "بداية الاستراحة",
      breakEndLabel: "نهاية الاستراحة",
      saveScheduleBtn: "حفظ جدول الدوام",
      leavesSectionTitle: "أيام الإجازات والتعطيل",
      leaveDateLabel: "تاريخ الإجازة *",
      leaveStartOpt: "من الساعة (اختياري)",
      leaveEndOpt: "إلى الساعة (اختياري)",
      leaveReasonLabel: "سبب الإجازة",
      leaveReasonPh: "مثال: إجازة سنوية / مؤتمر طبي",
      addLeaveBtn: "+ إضافة إجازة",
      deleteLeaveBtn: "حذف",
      noLeaves: "لا توجد إجازات قادمة مسجلة",
      fullDayLabel: "اليوم كامل",
      upcomingLeavesTag: "إجازات قادمة",
      expYearsUnit: "سنوات خبرة",
      addStaffTitle: "إضافة موظف / سكرتيرة جديدة",
      staffFullNameLabel: "الاسم الكامل *",
      staffFullNamePh: "مثال: سارة محمود (استقبال)",
      staffUsernameLabel: "اسم المستخدم أو البريد الإلكتروني *",
      staffUsernamePh: "مثال: reception1@clinic.jo",
      staffPasswordLabel: "كلمة المرور *",
      staffPasswordPh: "6 أحرف على الأقل",
      staffRoleLabel: "الدور الوظيفي",
      createStaffBtn: "إنشاء الحساب",
      staffListTitle: "قائمة حسابات العيادة",
      thFullName: "الاسم",
      thUsername: "اسم المستخدم / البريد",
      thRole: "الصلاحية",
      thCreatedAt: "تاريخ الإنشاء",
      noStaff: "لا توجد حسابات موظفين مسجلة",
      blockPhoneTitle: "حظر رقم هاتف مريض",
      blockPhoneLabel: "رقم الهاتف *",
      blockReasonLabel: "سبب الحظر (اختياري)",
      blockReasonPh: "مثال: تكرار عدم الحضور دون اعتذار",
      blockBtn: "حظر الرقم",
      blockedListTitle: "قائمة الأرقام المحظورة",
      unblockBtn: "إلغاء الحظر",
      noBlocked: "لا توجد أرقام محظورة حالياً",
      accessDeniedToast: "هذه العملية متاحة فقط لمدير العيادة"
    },
    en: {
      brandName: "Mawaidi JO",
      brandSub: "Clinic Management Portal",
      breadcrumbPortal: "Clinic Portal",
      showcasePill: "Trusted Healthcare Scheduling in Jordan",
      showcaseTitle: "Precision Clinic Scheduling in Seconds",
      showcaseDesc: "Unify live patient bookings, doctor schedules, and hourly clinic capacity controls inside one bilingual workspace.",
      feat1: "Real-time sync with patient web & mobile apps",
      feat2: "Built-in slot conflict & hourly capacity protection",
      feat3: "Full audit trail for every appointment transition",
      loginTitle: "Clinic Sign In",
      loginSubtitle: "Enter your username, email, or clinic code and password",
      clinicCodeLabel: "Username / Clinic Code",
      clinicCodePh: "e.g. owner@clinic.jo or CLN-101",
      passwordLabel: "Password",
      passwordPh: "Enter password",
      loginBtn: "Sign In to Portal",
      loggingIn: "Signing in...",
      loginRequiredErr: "Please enter username (or clinic code) and password",
      loginFailed: "Sign in failed. Please check your credentials",
      roleOwner: "Clinic Owner",
      roleReceptionist: "Receptionist",
      roleRecOption: "Receptionist (Appointments Only)",
      roleOwnerOption: "Clinic Owner",
      navOverview: "Overview",
      navOperations: "Operations",
      navResources: "Medical Staff",
      navConfig: "Configuration",
      tabDashboard: "Dashboard",
      tabAppts: "Appointments",
      tabCalendar: "Calendar",
      tabDoctors: "Doctors & Schedules",
      tabDoctorsReadOnly: "Doctors & Schedules",
      tabStaff: "Staff & Access",
      tabBlocked: "Blocked Patients",
      tabManual: "Manual Booking",
      tabSettings: "Clinic Settings",
      subDashboard: "KPIs, today's schedule, 14-day booking trends, and live activity",
      subAppts: "Search, filter, paginate, and manage appointment lifecycles",
      subCalendar: "Day, week, and month views by doctor and status",
      subDoctors: "Add doctors, edit profiles, toggle active status, and manage weekly hours & leaves",
      subDoctorsReadOnly: "Read-only directory of clinic doctors, weekly hours, and approved leaves",
      subStaff: "Create receptionist or owner accounts and manage portal access",
      subBlocked: "Manage phone numbers blocked from booking at this clinic",
      subManual: "Create a walk-in or phone booking with slot validation",
      subSettings: "Configure auto-approval, map link, and webhooks",
      headerSearchPh: "Search ref or phone...",
      notificationsTitle: "Notifications & Recent Activity",
      noNotifications: "No recent notifications",
      liveSync: "Live Sync",
      quickManualBtn: "+ Manual Booking",
      signOut: "Sign Out",
      statTotalAll: "Total Appointments",
      statTodayTotal: "Today's Appointments",
      statPending: "Pending",
      statConfirmed: "Confirmed",
      statCompleted: "Completed",
      statCancelled: "Cancelled / Rejected",
      statTotalAllMeta: "All recorded bookings",
      statTodayMeta: "Scheduled for today",
      statPendingMeta: "Awaiting clinic decision",
      statConfirmedMeta: "Ready for visit",
      statCompletedMeta: "Completed visits",
      statCancelledMeta: "Cancelled or rejected",
      autoApproveOn: "Auto-Approve: ON",
      autoApproveOff: "Auto-Approve: Manual",
      quickActionsTitle: "Quick Actions",
      reviewPendingBtn: "Review Pending",
      openCalendarBtn: "Open Calendar",
      trendsTitle: "Appointment Trends (14 Days)",
      trendsSub: "Live daily booking distribution from database",
      legendTotal: "Total",
      legendConfirmed: "Confirmed / Completed",
      legendCancelled: "Cancelled / Rejected",
      doctorsOverviewTitle: "Doctors Overview",
      doctorsOverviewSub: "Today's load and total appointments per doctor",
      upcomingTitle: "Upcoming Appointments",
      upcomingSub: "Next active bookings ordered chronologically",
      recentTitle: "Recent Appointments",
      recentSub: "Latest created bookings across portal and app",
      dailyActivityTitle: "Daily Activity",
      dailyActivitySub: "Latest audit transitions recorded in database",
      viewAllAppts: "View All",
      searchLabel: "Search",
      searchApptsPh: "Patient, phone, reference...",
      dateFromLabel: "From Date",
      dateToLabel: "To Date",
      doctorFilterLabel: "Doctor",
      allDoctors: "All Doctors",
      filterStatusLabel: "Status",
      filterAllStatuses: "All Statuses",
      sortLabel: "Sort By",
      sortDateDesc: "Date: Newest First",
      sortDateAsc: "Date: Earliest First",
      sortPatientAsc: "Patient Name (A-Z)",
      resetFiltersBtn: "Reset",
      refreshBtn: "Refresh",
      thRef: "Reference",
      thPatient: "Patient",
      thDoctor: "Doctor",
      thService: "Service / Specialty",
      thDate: "Date",
      thTime: "Time",
      thStatus: "Status",
      thSource: "Source",
      thActions: "Actions",
      srcManual: "Clinic Manual",
      srcOnline: "Online Booking",
      checkedInBadge: "Checked In",
      btnView: "Details",
      btnApprove: "Confirm",
      btnReject: "Reject",
      btnPropose: "Suggest Alt",
      btnReschedule: "Reschedule",
      btnCheckIn: "Check In",
      btnComplete: "Complete",
      btnCancel: "Cancel",
      btnNoShow: "No Show",
      pagePrev: "Prev",
      pageNext: "Next",
      showingLabel: "Showing",
      ofLabel: "of",
      emptyTitle: "No Matching Appointments",
      emptyDesc: "Adjust search filters or date range, or create a new manual booking.",
      emptyActivity: "No status transitions recorded yet",
      errorTitle: "Failed to Load Data",
      errorDesc: "Could not reach the backend API. Please try again.",
      retryBtn: "Retry",
      detailsTitle: "Appointment Details",
      detailsPatientInfo: "Patient Information",
      detailsDoctorService: "Doctor & Service",
      detailsScheduleInfo: "Date & Time",
      detailsIntegration: "Source & Integration",
      detailsExternalRef: "External Reference",
      detailsDecisionNote: "Decision Note",
      detailsPatientNotes: "Patient Notes",
      detailsHistoryTitle: "Status Audit History",
      detailsNoHistory: "No transitions recorded yet for this appointment",
      detailsWebhooksTitle: "Webhook Logs",
      calDay: "Day",
      calWeek: "Week",
      calMonth: "Month",
      calToday: "Today",
      calAddSlot: "+ Add Booking",
      manualTitle: "Create Manual Booking (Phone / Walk-in)",
      manualDoctor: "Doctor",
      manualPatientName: "Patient Full Name",
      manualPatientNamePh: "Enter patient full name",
      manualPhone: "Phone Number",
      manualPhonePh: "0790000000",
      manualVisitType: "Visit Type",
      visitNew: "New Visit",
      visitFollowUp: "Follow-Up",
      manualDate: "Appointment Date",
      manualTime: "Start Time (HH:mm)",
      manualNotes: "Notes",
      manualNotesPh: "Optional clinical or booking notes",
      manualSubmit: "Confirm & Create Booking",
      settingsTitle: "Clinic Settings & Integrations",
      settingsAutoLabel: "Auto-Approve Patient Bookings",
      settingsAutoHint: "Automatically confirm valid patient bookings without manual review.",
      settingsMapsLabel: "Google Maps URL",
      settingsWebhookLabel: "External Webhook URL",
      settingsMaxPerHourLabel: "Max Appointments Per Hour (1–12)",
      settingsMaxPerHourHint: "Controls maximum concurrent clinic hourly booking capacity.",
      settingsSave: "Save Settings",
      changePasswordBtn: "Change Password",
      changePasswordTitle: "Change Account Password",
      currentPasswordLabel: "Current Password *",
      newPasswordLabel: "New Password *",
      confirmPasswordLabel: "Confirm New Password *",
      passwordMismatchErr: "New password and confirmation do not match",
      logoutAllBtn: "Sign Out All Devices",
      proposeModalTitle: "Suggest Alternative Time Slot",
      proposeDate: "Proposed Date",
      proposeTime: "Proposed Time",
      proposeNote: "Note for Patient",
      proposeNotePh: "e.g. Doctor available at this time",
      proposeCancel: "Cancel",
      proposeSend: "Send Suggestion",
      rejectModalTitle: "Reject Appointment",
      rejectReasonLabel: "Rejection Reason (optional, visible to patient)",
      rejectReasonPh: "e.g. Doctor unavailable at requested slot",
      rejectConfirm: "Confirm Rejection",
      rescheduleModalTitle: "Reschedule Appointment",
      rescheduleDate: "New Date",
      rescheduleTime: "New Start Time",
      rescheduleNote: "Note (optional)",
      rescheduleConfirm: "Save New Slot",
      cancelModalTitle: "Confirm Clinic Cancellation",
      cancelReasonLabel: "Cancellation Reason (optional)",
      cancelConfirm: "Confirm Cancel",
      addDoctorBtn: "+ Add New Doctor",
      editDoctorBtn: "Edit Profile",
      scheduleLeavesBtn: "Schedule & Leaves",
      activateBtn: "Activate",
      deactivateBtn: "Deactivate",
      docActiveLabel: "Doctor Active Status",
      docActiveHint: "When disabled, patients cannot book with this doctor",
      statusActive: "Active",
      statusInactive: "Inactive",
      docModalAddTitle: "Add New Doctor",
      docModalEditTitle: "Edit Doctor Profile",
      docNameLabel: "Doctor Full Name *",
      docNamePh: "e.g. Dr. Ahmad Al-Omari",
      docTitleLabel: "Professional Title",
      docTitlePh: "e.g. Consultant Cardiologist",
      docSpecialtyLabel: "Medical Specialty *",
      docFeeLabel: "Consultation Fee (JOD) *",
      docDurationLabel: "Slot Duration (Minutes) *",
      docExpLabel: "Experience (Years)",
      docPhotoLabel: "Doctor Profile Photo (Optional)",
      docPhotoPickBtn: "Choose / Take Photo",
      docPhotoRemoveBtn: "Remove Photo",
      docPhotoUploading: "Uploading photo...",
      docPhotoUploaded: "Photo uploaded successfully",
      docPhotoHint: "JPG, PNG, WEBP — Max 5 MB",
      docBioLabel: "Doctor Bio",
      docBioPh: "Short bio visible to patients in the app...",
      saveChangesBtn: "Save Changes",
      saveDoctorBtn: "Save Doctor",
      schedModalTitle: "Manage Weekly Schedule & Leaves",
      weeklyScheduleTitle: "Weekly Working Schedule (7 Days)",
      workingDayLabel: "Working Day",
      startTimeLabel: "Start Time",
      endTimeLabel: "End Time",
      breakStartLabel: "Break Start",
      breakEndLabel: "Break End",
      saveScheduleBtn: "Save Weekly Schedule",
      leavesSectionTitle: "Leave Days & Time Off",
      leaveDateLabel: "Leave Date *",
      leaveStartOpt: "From Time (Optional)",
      leaveEndOpt: "To Time (Optional)",
      leaveReasonLabel: "Reason",
      leaveReasonPh: "e.g. Annual Leave / Conference",
      addLeaveBtn: "+ Add Leave",
      deleteLeaveBtn: "Delete",
      noLeaves: "No upcoming leaves scheduled",
      fullDayLabel: "Full Day",
      upcomingLeavesTag: "upcoming leaves",
      expYearsUnit: "yrs exp",
      addStaffTitle: "Add Clinic Staff Member",
      staffFullNameLabel: "Full Name *",
      staffFullNamePh: "e.g. Sara Mahmoud",
      staffUsernameLabel: "Username or Email *",
      staffUsernamePh: "e.g. reception1@clinic.jo",
      staffPasswordLabel: "Password *",
      staffPasswordPh: "Minimum 6 characters",
      staffRoleLabel: "Role",
      createStaffBtn: "Create Account",
      staffListTitle: "Clinic Staff Accounts",
      thFullName: "Full Name",
      thUsername: "Username / Email",
      thRole: "Role",
      thCreatedAt: "Created",
      noStaff: "No staff accounts found",
      blockPhoneTitle: "Block Patient Phone Number",
      blockPhoneLabel: "Patient Phone *",
      blockReasonLabel: "Block Reason (Optional)",
      blockReasonPh: "e.g. Repeated no-shows",
      blockBtn: "Block Number",
      blockedListTitle: "Blocked Phone Numbers",
      unblockBtn: "Unblock",
      noBlocked: "No blocked patient phone numbers",
      accessDeniedToast: "This action is restricted to Clinic Owners"
    }
  };

  const STATUS_META = {
    0: { tone: "warn", ar: "بانتظار التأكيد", en: "Pending" },
    1: { tone: "ok", ar: "مؤكد", en: "Confirmed" },
    2: { tone: "info", ar: "مرتبط بالعيادة", en: "Synced" },
    3: { tone: "ok", ar: "مكتمل", en: "Completed" },
    4: { tone: "bad", ar: "ملغي من المريض", en: "Cancelled (Patient)" },
    5: { tone: "bad", ar: "ملغي من العيادة", en: "Cancelled (Clinic)" },
    6: { tone: "neutral", ar: "لم يحضر", en: "No Show" },
    7: { tone: "bad", ar: "مرفوض من العيادة", en: "Rejected" },
    8: { tone: "info", ar: "مقترح موعد بديل", en: "Reschedule Proposed" }
  };

  function getLang() {
    return localStorage.getItem("mwd_lang") === "en" ? "en" : "ar";
  }

  function applyLangToDocument(lang) {
    document.documentElement.lang = lang;
    document.documentElement.dir = lang === "en" ? "ltr" : "rtl";
  }

  function setLang(lang, callback) {
    const next = lang === "en" ? "en" : "ar";
    localStorage.setItem("mwd_lang", next);
    applyLangToDocument(next);
    if (typeof callback === "function") callback(next);
  }

  function t(key) {
    const lang = getLang();
    return (I18N[lang] && I18N[lang][key]) || I18N.ar[key] || key;
  }

  function escapeHtml(value) {
    return String(value ?? "")
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;")
      .replace(/'/g, "&#39;");
  }

  function statusTone(status) {
    return (STATUS_META[Number(status)] || { tone: "neutral" }).tone;
  }

  function statusText(status, fallbackLabel) {
    const meta = STATUS_META[Number(status)];
    if (!meta) return fallbackLabel || "Unknown";
    return getLang() === "en" ? meta.en : (fallbackLabel || meta.ar);
  }

  function statusBadge(status, fallbackLabel) {
    return `<span class="mwd-badge ${statusTone(status)}">${escapeHtml(statusText(status, fallbackLabel))}</span>`;
  }

  function integrationBadge(status) {
    const map = {
      Synced: { tone: "ok", ar: "متزامن", en: "Synced" },
      PendingSync: { tone: "warn", ar: "بانتظار المزامنة", en: "Pending Sync" },
      NotRequired: { tone: "neutral", ar: "غير مطلوب", en: "Not Required" }
    };
    const item = map[status] || map.NotRequired;
    return `<span class="mwd-badge ${item.tone}">${escapeHtml(getLang() === "en" ? item.en : item.ar)}</span>`;
  }

  function sourceLabel(src) {
    return src === "ManualClinic" ? t("srcManual") : t("srcOnline");
  }

  function formatDateTimeIso(iso) {
    if (!iso) return "—";
    try {
      const normalized = /[Zz]|[+-]\d{2}:\d{2}$/.test(String(iso)) ? String(iso) : `${iso}Z`;
      const d = new Date(normalized);
      if (isNaN(d.getTime())) return String(iso);
      return d.toLocaleString(getLang() === "en" ? "en-GB" : "ar-JO", {
        timeZone: "Asia/Amman",
        year: "numeric",
        month: "2-digit",
        day: "2-digit",
        hour: "2-digit",
        minute: "2-digit"
      });
    } catch {
      return String(iso);
    }
  }

  function toast(message, type = "ok") {
    let stack = document.getElementById("mwdToastStack");
    if (!stack) {
      stack = document.createElement("div");
      stack.id = "mwdToastStack";
      stack.className = "mwd-toast-stack";
      document.body.appendChild(stack);
    }
    const item = document.createElement("div");
    item.className = `mwd-toast ${type}`;
    item.innerHTML = `
      <span>${escapeHtml(message)}</span>
      <button type="button" style="background:none;border:none;color:#94a3b8;cursor:pointer;font-size:16px;line-height:1;" aria-label="Close">&times;</button>
    `;
    const dismiss = () => { if (item.parentNode) item.parentNode.removeChild(item); };
    item.querySelector("button").addEventListener("click", dismiss);
    stack.appendChild(item);
    setTimeout(dismiss, 4200);
  }

  function renderEmpty(title, desc, actionHtml = "") {
    return `
      <div class="mwd-empty">
        <div class="mwd-state-icon">
          <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="1.8">
            <rect x="3" y="4" width="18" height="18" rx="3"></rect>
            <path d="M16 2v4M8 2v4M3 10h18"></path>
          </svg>
        </div>
        <h4 class="mwd-state-title">${escapeHtml(title)}</h4>
        <p class="mwd-state-desc">${escapeHtml(desc)}</p>
        ${actionHtml}
      </div>
    `;
  }

  function renderError(title, desc, retryAttr = "") {
    return `
      <div class="mwd-error-state">
        <div class="mwd-state-icon">
          <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="1.8">
            <circle cx="12" cy="12" r="9"></circle>
            <path d="M12 8v5M12 16h.01"></path>
          </svg>
        </div>
        <h4 class="mwd-state-title">${escapeHtml(title)}</h4>
        <p class="mwd-state-desc">${escapeHtml(desc)}</p>
        ${retryAttr ? `<button type="button" class="mwd-btn mwd-btn-secondary mwd-btn-sm" ${retryAttr}>${escapeHtml(t("retryBtn"))}</button>` : ""}
      </div>
    `;
  }

  function renderTableSkeleton(cols = 6, rows = 4) {
    let html = "";
    for (let r = 0; r < rows; r++) {
      html += "<tr>";
      for (let c = 0; c < cols; c++) {
        const w = c === 0 ? "88px" : c === cols - 1 ? "110px" : "75%";
        html += `<td><div class="mwd-skeleton" style="height:14px;width:${w};"></div></td>`;
      }
      html += "</tr>";
    }
    return html;
  }

  function renderTrendsChart(days) {
    if (!Array.isArray(days) || days.length === 0) {
      return renderEmpty(t("emptyTitle"), t("emptyActivity"));
    }
    const maxVal = Math.max(4, ...days.map(d => Number(d.total || 0)));
    const w = 680;
    const h = 210;
    const padL = 32;
    const padR = 14;
    const padT = 18;
    const padB = 34;
    const plotW = w - padL - padR;
    const plotH = h - padT - padB;
    const slotW = plotW / days.length;
    const barW = Math.min(24, Math.max(10, slotW * 0.52));

    const gridLines = [0, 0.5, 1].map(frac => {
      const y = padT + plotH * (1 - frac);
      const val = Math.round(maxVal * frac);
      return `
        <line x1="${padL}" y1="${y}" x2="${w - padR}" y2="${y}" stroke="#e2e8f0" stroke-dasharray="3 3" />
        <text x="${padL - 6}" y="${y + 4}" text-anchor="end" font-size="10" fill="#64748b">${val}</text>
      `;
    }).join("");

    const bars = days.map((d, i) => {
      const cx = padL + slotW * i + slotW / 2;
      const total = Number(d.total || 0);
      const ok = Number(d.confirmed || 0) + Number(d.completed || 0);
      const bad = Number(d.cancelled || 0);
      const totalH = (total / maxVal) * plotH;
      const okH = (ok / maxVal) * plotH;
      const badH = (bad / maxVal) * plotH;
      const label = String(d.date || "").slice(5);
      const x = cx - barW / 2;
      return `
        <g>
          <title>${escapeHtml(d.date)}: ${total} (${ok} / ${bad})</title>
          <rect x="${x}" y="${padT + plotH - totalH}" width="${barW}" height="${Math.max(2, totalH)}" rx="4" fill="#cbd5e1" opacity="0.55" />
          ${ok > 0 ? `<rect x="${x}" y="${padT + plotH - okH}" width="${barW}" height="${okH}" rx="4" fill="#0f766e" />` : ""}
          ${bad > 0 ? `<rect x="${x}" y="${padT + plotH - badH}" width="${barW}" height="${Math.min(badH, totalH)}" rx="4" fill="#ef4444" opacity="0.75" />` : ""}
          <text x="${cx}" y="${h - 10}" text-anchor="middle" font-size="10" fill="#64748b">${escapeHtml(label)}</text>
        </g>
      `;
    }).join("");

    return `
      <svg viewBox="0 0 ${w} ${h}" style="width:100%;min-width:480px;height:210px;display:block;" dir="ltr">
        ${gridLines}
        ${bars}
      </svg>
    `;
  }

  applyLangToDocument(getLang());

  global.MawaidiUI = {
    getLang,
    setLang,
    t,
    escapeHtml,
    statusTone,
    statusText,
    statusBadge,
    integrationBadge,
    sourceLabel,
    formatDateTimeIso,
    toast,
    renderEmpty,
    renderError,
    renderTableSkeleton,
    renderTrendsChart
  };
})(window);
