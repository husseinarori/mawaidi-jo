"""Idempotent Jordanian seed script populating governorates, areas, sectors, providers, schedules, and bookings."""

from datetime import date, datetime, time, timedelta

from sqlalchemy import func, select
from sqlalchemy.ext.asyncio import AsyncSession

from app.core.security import hash_api_key, hash_password, normalize_jordan_phone
from app.models import (
    ApiKey,
    Appointment,
    AppointmentSource,
    AppointmentStatus,
    AppointmentStatusLog,
    Area,
    AuditLog,
    BlockedPeriod,
    BookingMode,
    Category,
    CategoryField,
    Governorate,
    NotificationOutbox,
    Provider,
    ProviderStatus,
    Resource,
    ResourceService,
    Review,
    Role,
    ScheduleBreak,
    Service,
    User,
    UserRole,
    WeeklySchedule,
)
from app.services.availability import get_amman_now, to_jordan_day_of_week


DEMO_API_KEY_RAW = "mwd_live_demo_mawaidi_jordan_2026"

DEMO_ACCOUNTS = [
    {
        "role_key": "customer",
        "label_ar": "عميل (زيد المجالي)",
        "label_en": "Customer (Zaid Al-Majali)",
        "full_name": "زيد محمود المجالي",
        "phone": "0795551234",
        "email": "customer@mawaidi.jo",
        "password": "Customer2026!",
        "role": UserRole.CUSTOMER.value,
    },
    {
        "role_key": "clinic_owner",
        "label_ar": "مدير عيادة (د. سارة العجلوني)",
        "label_en": "Clinic Owner (Dr. Sara Al-Ajlouni)",
        "full_name": "د. سارة العجلوني",
        "phone": "0791112233",
        "email": "clinic@mawaidi.jo",
        "password": "Provider2026!",
        "role": UserRole.PROVIDER_OWNER.value,
    },
    {
        "role_key": "lab_manager",
        "label_ar": "مدير مختبر (د. خالد الخطيب)",
        "label_en": "Lab Manager (Dr. Khaled Al-Khatib)",
        "full_name": "د. خالد الخطيب",
        "phone": "0782223344",
        "email": "lab@mawaidi.jo",
        "password": "Provider2026!",
        "role": UserRole.PROVIDER_OWNER.value,
    },
    {
        "role_key": "barber_owner",
        "label_ar": "صاحب صالون (معن الكردي - الزرقاء)",
        "label_en": "Barbershop Owner (Maen Al-Kurdi)",
        "full_name": "معن الكردي",
        "phone": "0773334455",
        "email": "barber@mawaidi.jo",
        "password": "Provider2026!",
        "role": UserRole.PROVIDER_OWNER.value,
    },
    {
        "role_key": "super_admin",
        "label_ar": "المدير العام للمنصة (م. طارق الحوراني)",
        "label_en": "Super Admin (Eng. Tareq Al-Hourani)",
        "full_name": "م. طارق الحوراني",
        "phone": "0790000001",
        "email": "admin@mawaidi.jo",
        "password": "MawaidiAdmin2026!",
        "role": UserRole.SUPER_ADMIN.value,
    },
]


async def seed_database(session: AsyncSession) -> None:
    """Populate realistic Jordanian data idempotently on first startup."""
    existing_gov_count = (await session.execute(select(func.count(Governorate.id)))).scalar_one()
    if existing_gov_count > 0:
        return

    # 1. Roles
    roles_data = [
        ("super_admin", "مدير النظام العام", "Super Admin", ["*"]),
        ("provider_owner", "مالك مزود خدمة", "Provider Owner", ["provider:*", "appointments:*"]),
        ("provider_staff", "موظف استقبال / مختص", "Provider Staff", ["appointments:read", "appointments:status"]),
        ("customer", "مستخدم / عميل", "Customer", ["bookings:create", "bookings:self"]),
    ]
    for name, l_ar, l_en, perms in roles_data:
        session.add(Role(name=name, label_ar=l_ar, label_en=l_en, permissions_json=perms))

    # 2. All 12 Jordanian Governorates + 30+ real areas
    gov_specs = [
        ("عمّان", "Amman", "amman", 1, [
            ("عبدون", "Abdoun", "abdoun"),
            ("خلدا", "Khalda", "khalda"),
            ("الصويفية", "Sweifieh", "sweifieh"),
            ("الشميساني", "Shmeisani", "shmeisani"),
            ("طبربور", "Tabarbour", "tabarbour"),
            ("مرج الحمام", "Marj Al-Hamam", "marj-al-hamam"),
            ("الجبيهة", "Jubaiha", "jubaiha"),
            ("تلاع العلي", "Tla' Al-Ali", "tla-al-ali"),
            ("وسط البلد", "Downtown", "downtown-amman"),
            ("جبل الحسين", "Jabal Al-Hussein", "jabal-al-hussein"),
            ("الرابية", "Al-Rabieh", "al-rabieh"),
            ("دابوق", "Dabouq", "dabouq"),
            ("شارع مكة", "Mecca Street", "mecca-street"),
            ("البيادر", "Al-Bayader", "al-bayader"),
            ("جبل عمّان", "Jabal Amman", "jabal-amman"),
        ]),
        ("الزرقاء", "Zarqa", "zarqa", 2, [
            ("الزرقاء الجديدة", "New Zarqa", "new-zarqa"),
            ("الرصيفة", "Russeifa", "russeifa"),
            ("الهاشمية", "Al-Hashimiyah", "al-hashimiyah"),
            ("شارع الأوتوستراد", "Autostrad", "autostrad"),
            ("الضليل", "Al-Dulayl", "al-dulayl"),
            ("حي الحسين", "Hayy Al-Hussein", "hayy-al-hussein"),
            ("الغويرية", "Al-Ghuwayriyah", "al-ghuwayriyah"),
        ]),
        ("إربد", "Irbid", "irbid", 3, [
            ("وسط إربد", "Irbid Downtown", "irbid-downtown"),
            ("حي الجامعة", "University District", "irbid-university"),
            ("الحي الشرقي", "Eastern District", "irbid-eastern"),
        ]),
        ("العقبة", "Aqaba", "aqaba", 4, [
            ("وسط العقبة", "Aqaba Center", "aqaba-center"),
            ("الشاطئ الجنوبي", "South Beach", "aqaba-south-beach"),
        ]),
        ("البلقاء", "Balqa", "balqa", 5, [
            ("السلط", "Al-Salt", "al-salt"),
            ("الفحيص", "Fuheis", "fuheis"),
        ]),
        ("مادبا", "Madaba", "madaba", 6, [
            ("وسط مادبا", "Madaba Center", "madaba-center"),
        ]),
        ("المفرق", "Mafraq", "mafraq", 7, [
            ("وسط المفرق", "Mafraq Center", "mafraq-center"),
        ]),
        ("جرش", "Jerash", "jerash", 8, [
            ("وسط جرش", "Jerash Center", "jerash-center"),
        ]),
        ("عجلون", "Ajloun", "ajloun", 9, [
            ("وسط عجلون", "Ajloun Center", "ajloun-center"),
        ]),
        ("الكرك", "Karak", "karak", 10, [
            ("وسط الكرك", "Karak Center", "karak-center"),
        ]),
        ("الطفيلة", "Tafilah", "tafilah", 11, [
            ("وسط الطفيلة", "Tafilah Center", "tafilah-center"),
        ]),
        ("معان", "Ma'an", "maan", 12, [
            ("وسط معان", "Ma'an Center", "maan-center"),
        ]),
    ]

    gov_map: dict[str, Governorate] = {}
    area_map: dict[str, Area] = {}
    for name_ar, name_en, slug, sort_order, areas in gov_specs:
        gov = Governorate(
            name_ar=name_ar,
            name_en=name_en,
            slug=slug,
            is_active=True,
            sort_order=sort_order,
        )
        session.add(gov)
        await session.flush()
        gov_map[slug] = gov
        for a_ar, a_en, a_slug in areas:
            area = Area(
                governorate_id=gov.id,
                name_ar=a_ar,
                name_en=a_en,
                slug=a_slug,
                is_active=True,
            )
            session.add(area)
            await session.flush()
            area_map[a_slug] = area

    # 3. Categories & Dynamic Fields
    cat_specs = [
        (
            "العيادات الطبية",
            "Medical & Dental Clinics",
            "medical-clinics",
            "stethoscope",
            "#0D9488",
            "حجز مواعيد أطباء الاختصاص، طب الأسنان، والعلاج الطبيعي في مختلف محافظات المملكة.",
            False,
            30,
            1,
            [
                ("insurance_accepted", "التأمين الطبي المقبول", "Accepted Insurance", "multiselect",
                 ["نقابة الأطباء", "التأمين الصحي المدني", "MedService", "GlobeMed", "NatHealth"], False),
                ("parking_available", "يتوفر موقف سيارات", "Parking Available", "boolean", None, False),
            ],
        ),
        (
            "المختبرات الطبية",
            "Medical Laboratories",
            "medical-labs",
            "flask-conical",
            "#0284C7",
            "فحوصات الدم الشاملة، الفحوصات الدورية، وسحب العينات المنزلي مع تعليمات التحضير المسبقة.",
            True,
            20,
            2,
            [
                ("home_visit_available", "خدمة السحب المنزلي", "Home Sample Collection", "boolean", None, False),
                ("same_day_results", "نتائج في نفس اليوم", "Same-Day Digital Results", "boolean", None, False),
            ],
        ),
        (
            "صالونات الحلاقة الرجالية",
            "Men's Barbershops",
            "barbershops",
            "scissors",
            "#B45309",
            "حجز مباشر مع أمهر الحلاقين لقصة الشعر، العناية باللحية، وتجهيز المناسبات بدون انتظار.",
            False,
            30,
            3,
            [
                ("vip_room_available", "غرفة VIP خاصة", "Private VIP Room", "boolean", None, False),
                ("kids_friendly", "قسم مخصص للأطفال", "Kids Friendly", "boolean", None, False),
            ],
        ),
        (
            "مراكز التجميل والعناية",
            "Beauty & Care Salons",
            "beauty-salons",
            "sparkles",
            "#BE185D",
            "جلسات العناية بالبشرة، السبا، والتجميل في بيئة مريحة وبخصوصية تامة.",
            False,
            45,
            4,
            [
                ("target_gender", "الفئة المستهدفة", "Target Audience", "select",
                 ["سيدات فقط", "قسم عائلي"], True),
                ("private_suites", "غرف عناية خاصة", "Private Care Suites", "boolean", None, False),
            ],
        ),
        (
            "مراكز صيانة السيارات",
            "Auto Maintenance & Inspection",
            "auto-maintenance",
            "wrench",
            "#4338CA",
            "صيانة دورية، فحص كمبيوتر، وخدمة سيارات الهايبرد والكهرباء بمواعيد دقيقة.",
            False,
            60,
            5,
            [
                ("vehicle_type", "أنواع المركبات المخدومة", "Supported Vehicles", "multiselect",
                 ["بنزين", "هايبرد", "كهرباء", "ديزل"], True),
                ("computer_diagnostics", "فحص كمبيوتر متقدم", "Computer Diagnostics", "boolean", None, False),
            ],
        ),
        (
            "مراكز تدريب واستشارات",
            "Training & Consulting Centers",
            "training-consulting",
            "graduation-cap",
            "#0F766E",
            "استشارات مهنية وتقنية، دورات تدريبية، وجلسات تطوير أعمال فردية وجماعية.",
            False,
            60,
            6,
            [
                ("session_format", "نمط الجلسات", "Session Format", "select",
                 ["حضوري", "أونلاين", "هجين"], True),
                ("certificate_issued", "شهادة حضور معتمدة", "Accredited Certificate", "boolean", None, False),
            ],
        ),
    ]

    cat_map: dict[str, Category] = {}
    for c_ar, c_en, c_slug, icon, color, desc, prep, dur, order, fields in cat_specs:
        cat = Category(
            name_ar=c_ar,
            name_en=c_en,
            slug=c_slug,
            icon=icon,
            color_hex=color,
            description_ar=desc,
            requires_prep_instructions=prep,
            default_slot_duration_min=dur,
            is_active=True,
            sort_order=order,
        )
        session.add(cat)
        await session.flush()
        cat_map[c_slug] = cat
        for f_key, l_ar, l_en, f_type, opts, req in fields:
            session.add(
                CategoryField(
                    category_id=cat.id,
                    field_key=f_key,
                    label_ar=l_ar,
                    label_en=l_en,
                    field_type=f_type,
                    options_json=opts,
                    is_required=req,
                )
            )

    # 4. Demo & Provider Owner Users
    user_map: dict[str, User] = {}
    for acc in DEMO_ACCOUNTS:
        u = User(
            full_name=acc["full_name"],
            phone=normalize_jordan_phone(acc["phone"]),
            email=acc["email"],
            password_hash=hash_password(acc["password"]),
            role=acc["role"],
            is_active=True,
            is_verified=True,
        )
        session.add(u)
        await session.flush()
        user_map[acc["role_key"]] = u

    extra_owners_spec = [
        ("owner_dental", "د. رامي النسور", "0794445566", "dental@mawaidi.jo"),
        ("owner_rehab", "أ. هبة الصمادي", "0796667788", "rehab@mawaidi.jo"),
        ("owner_lab_zarqa", "د. إياد الشوابكة", "0787778899", "zarqalab@mawaidi.jo"),
        ("owner_salon_basha", "وسام حداد", "0778889900", "basha@mawaidi.jo"),
        ("owner_rose", "أمل الخصاونة", "0799991122", "rose@mawaidi.jo"),
        ("owner_lavender", "لينا الدباس", "0791239876", "lavender@mawaidi.jo"),
        ("owner_auto_zarqa", "م. سامر أبو رمان", "0785554433", "mohtarif@mawaidi.jo"),
        ("owner_auto_bayader", "م. رائد القضاة", "0774443322", "goldenstar@mawaidi.jo"),
        ("owner_afaq", "د. ناصر الفاعوري", "0798887766", "afaq@mawaidi.jo"),
        ("owner_irbid_eye", "د. حسام بني هاني", "0793216540", "irbidclinic@mawaidi.jo"),
    ]
    for key, fname, phone, email in extra_owners_spec:
        u = User(
            full_name=fname,
            phone=normalize_jordan_phone(phone),
            email=email,
            password_hash=hash_password("Provider2026!"),
            role=UserRole.PROVIDER_OWNER.value,
            is_active=True,
            is_verified=True,
        )
        session.add(u)
        await session.flush()
        user_map[key] = u

    # Helper for adding weekly schedules
    async def add_schedule_pattern(
        provider_id: int,
        working_days: list[int],
        start_t: time,
        end_t: time,
        break_range: tuple[time, time, str] | None = None,
        extra_day: tuple[int, time, time] | None = None,
    ) -> None:
        for dow in range(7):
            if extra_day and dow == extra_day[0]:
                ws = WeeklySchedule(
                    provider_id=provider_id,
                    resource_id=None,
                    day_of_week=dow,
                    start_time=extra_day[1],
                    end_time=extra_day[2],
                    is_working_day=True,
                )
                session.add(ws)
                await session.flush()
                continue

            is_work = dow in working_days
            ws = WeeklySchedule(
                provider_id=provider_id,
                resource_id=None,
                day_of_week=dow,
                start_time=start_t if is_work else time(9, 0),
                end_time=end_t if is_work else time(17, 0),
                is_working_day=is_work,
            )
            session.add(ws)
            await session.flush()
            if is_work and break_range:
                session.add(
                    ScheduleBreak(
                        weekly_schedule_id=ws.id,
                        break_start=break_range[0],
                        break_end=break_range[1],
                        label_ar=break_range[2],
                    )
                )

    # 5. Providers (13 realistic Jordanian providers across sectors & governorates)
    providers_spec = [
        {
            "key": "shifa",
            "owner": "clinic_owner",
            "cat": "medical-clinics",
            "gov": "amman",
            "area": "khalda",
            "name_ar": "عيادات الشفاء التخصصية - خلدا",
            "name_en": "Al-Shifa Specialty Clinics - Khalda",
            "slug": "al-shifa-clinics-khalda",
            "bio_ar": "مجمع عيادات طبية متكامل يضم نخبة من استشاريي الباطنية والطب العام وأمراض الجهاز التنفسي بأحدث الأجهزة التشخيصية.",
            "address": "شارع وصفي التل (الجاردنز)، بجانب إشارة خلدا، مجمع الشفاء الطبي الطابق 2",
            "landmark": "مقابل السيفوي خلدا",
            "lat": 31.9964,
            "lng": 35.8473,
            "phone": "0791112233",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 3,
            "buffer": 5,
            "featured": True,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"insurance_accepted": ["نقابة الأطباء", "MedService", "GlobeMed"], "parking_available": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(9, 0), time(19, 0)),
            "break": (time(13, 30), time(14, 15), "استراحة صلاة وغداء"),
            "extra_day": None,
            "resources": [
                ("د. سارة العجلوني", "Dr. Sara Al-Ajlouni", "استشارية أمراض الباطنية والسكري", "الباطنية والغدد", 1),
                ("د. عمر الطراونة", "Dr. Omar Al-Tarawneh", "أخصائي الطب العام والطوارئ", "طب الأسرة", 1),
            ],
            "services": [
                ("استشارة باطنية شاملة", "Comprehensive Internal Medicine Consult", "فحص سريري شامل مع مراجعة التحاليل وخطة علاجية", 30, 25.0, None),
                ("كشفية طب عام ومتابعة", "General Practice Consultation", "فحص عام، ضغط، حرارة، ووصفة علاجية فورية", 20, 15.0, None),
                ("فحص السكري التراكمي وخطة التغذية", "Diabetes & Metabolic Follow-up", "متابعة شاملة لمستويات السكر والضغط", 30, 20.0, "يرجى إحضار آخر فحوصات مخبرية إن وجدت"),
                ("تخطيط قلب كهربائي + استشارة", "ECG & Cardiac Check", "إجراء تخطيط قلب فوري مع قراءة الطبيب", 40, 35.0, None),
            ],
        },
        {
            "key": "ibtisama",
            "owner": "owner_dental",
            "cat": "medical-clinics",
            "gov": "amman",
            "area": "abdoun",
            "name_ar": "مركز الابتسامة لطب وتقويم الأسنان - عبدون",
            "name_en": "Al-Ibtisama Dental & Orthodontics - Abdoun",
            "slug": "al-ibtisama-dental-abdoun",
            "bio_ar": "عيادة أسنان متخصصة بتجميل الابتسامة، زراعة الأسنان، وتقويم الأسنان الرقمي ثلاثي الأبعاد.",
            "address": "دوار عبدون، شارع الأميرة بسمة، مبنى 42",
            "landmark": "قرب السفارة الأمريكية السابقة",
            "lat": 31.9412,
            "lng": 35.8878,
            "phone": "0794445566",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 4,
            "buffer": 10,
            "featured": True,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"insurance_accepted": ["NatHealth", "MedService"], "parking_available": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(10, 0), time(20, 0)),
            "break": (time(14, 0), time(14, 30), "استراحة تعقيم وغداء"),
            "extra_day": None,
            "resources": [
                ("د. رامي النسور", "Dr. Rami Al-Nsour", "أخصائي تقويم وتجميل الأسنان", "تقويم الأسنان", 1),
                ("د. ريم الحديدي", "Dr. Reem Al-Hadidi", "طبيبة أسنان وتنظيف لثة", "علاج الجذور واللثة", 1),
            ],
            "services": [
                ("تنظيف أسنان وإزالة التكلسات", "Dental Scaling & Polishing", "تنظيف عميق بالموجات فوق الصوتية وتلميع", 30, 25.0, None),
                ("استشارة تقويم أسنان + أشعة بانوراما", "Orthodontic Consult & Scan", "تقييم رقمي ثلاثي الأبعاد لخطة التقويم", 45, 30.0, None),
                ("تبييض أسنان بالليزر", "Laser Teeth Whitening", "جلسة تبييض آمنة ونتائج فورية", 60, 85.0, "تجنب القهوة والشاي قبل الجلسة بساعتين"),
            ],
        },
        {
            "key": "amal_rehab",
            "owner": "owner_rehab",
            "cat": "medical-clinics",
            "gov": "amman",
            "area": "tabarbour",
            "name_ar": "مركز الأمل للعلاج الطبيعي والتأهيل - طبربور",
            "name_en": "Al-Amal Physiotherapy & Rehab - Tabarbour",
            "slug": "al-amal-rehab-tabarbour",
            "bio_ar": "علاج إصابات الملاعب، آلام الديسك والعمود الفقري، والتأهيل الحركي بعد العمليات الجراحية.",
            "address": "طبربور، شارع الشهيد، مجمع النخيل التجاري",
            "landmark": "قرب إشارات طبربور",
            "lat": 31.9998,
            "lng": 35.9442,
            "phone": "0796667788",
            "booking_mode": BookingMode.MANUAL_APPROVAL.value,
            "cancel_h": 6,
            "buffer": 5,
            "featured": False,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"insurance_accepted": ["التأمين الصحي المدني", "نقابة الأطباء"], "parking_available": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(9, 0), time(18, 0)),
            "break": (time(13, 0), time(14, 0), "استراحة الغداء"),
            "extra_day": None,
            "resources": [
                ("أ. هبة الصمادي", "Heba Al-Smadi", "أخصائية علاج طبيعي وتأهيل", "تأهيل العمود الفقري", 1),
                ("أ. طارق بني مصطفى", "Tareq Bani Mustafa", "أخصائي إصابات رياضية", "علاج يدوي وكهربائي", 1),
            ],
            "services": [
                ("جلسة تقييم وعلاج طبيعي أولى", "Initial Physiotherapy Assessment", "تقييم حركي شامل مع جلسة علاج أولى", 45, 22.0, "ارتداء ملابس رياضية مريحة"),
                ("جلسة تأهيل إصابات الملاعب", "Sports Injury Rehab Session", "تمارين علاجية وموجات فوق صوتية", 45, 25.0, None),
            ],
        },
        {
            "key": "deqqa_lab",
            "owner": "lab_manager",
            "cat": "medical-labs",
            "gov": "amman",
            "area": "shmeisani",
            "name_ar": "مختبرات الدقة الطبية - الشميساني",
            "name_en": "Al-Deqqa Medical Laboratories - Shmeisani",
            "slug": "al-deqqa-labs-shmeisani",
            "bio_ar": "مختبر تحاليل طبية معتمد دولياً يقدم نتائج دقيقة خلال ساعات مع غرف سحب عينات مجهزة.",
            "address": "الشميساني، شارع عبد الحميد شرف، بجانب المستشفى التخصصي",
            "landmark": "قرب تقاطع الكومودور",
            "lat": 31.9693,
            "lng": 35.9016,
            "phone": "0782223344",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 2,
            "buffer": 0,
            "featured": True,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"home_visit_available": True, "same_day_results": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(7, 30), time(18, 0)),
            "break": (time(13, 0), time(13, 30), "استراحة قصيرة"),
            "extra_day": (5, time(9, 0), time(13, 0)),
            "resources": [
                ("غرفة سحب عينات 1", "Sample Collection Room 1", "محطة سحب عينات سريعة (سعة 3 مراجعين)", "فحوصات عامة وصيام", 3),
                ("فني مختبر: أ. ميسون الزيود", "Lab Specialist: Maysoon Al-Zyoud", "أخصائية سحب عينات أطفال وحالات خاصة", "سحب عينات دقيق", 1),
            ],
            "services": [
                ("باقة الفحص الدوري الشامل (صيام)", "Comprehensive Wellness Panel", "يشمل CBC، السكر التراكمي، الدهنيات، وظائف الكبد والكلى", 20, 38.0, "صيام 8-12 ساعة قبل الموعد (يسمح بشرب الماء فقط)"),
                ("فحص فيتامين دال و B12 والحديد", "Vitamins D, B12 & Ferritin Panel", "تحليل دقيق لنقص الفيتامينات والمخزون", 15, 24.0, None),
                ("تحليل وظائف الغدة الدرقية TSH / FT4", "Thyroid Function Panel", "نتائج مخبرية خلال 4 ساعات عبر واتساب", 15, 18.0, None),
            ],
        },
        {
            "key": "hayat_lab",
            "owner": "owner_lab_zarqa",
            "cat": "medical-labs",
            "gov": "zarqa",
            "area": "new-zarqa",
            "name_ar": "مختبر الحياة للتحاليل - الزرقاء الجديدة",
            "name_en": "Al-Hayat Diagnostic Lab - New Zarqa",
            "slug": "al-hayat-lab-new-zarqa",
            "bio_ar": "خدمات الفحص الطبي الشامل وفحوصات ما قبل الزواج والحساسية في قلب الزرقاء الجديدة.",
            "address": "الزرقاء الجديدة، شارع 36، مجمع الرواد الطبي",
            "landmark": "قرب دوار البتراوي",
            "lat": 32.0728,
            "lng": 36.0880,
            "phone": "0787778899",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 2,
            "buffer": 0,
            "featured": False,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"home_visit_available": True, "same_day_results": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(8, 0), time(17, 0)),
            "break": (time(13, 0), time(13, 30), "استراحة صلاة الظهر"),
            "extra_day": None,
            "resources": [
                ("غرفة سحب عينات رئيسية", "Main Sampling Bay", "سعة مزدوجة لتقليل وقت الانتظار", "تحاليل عامة", 2),
            ],
            "services": [
                ("فحص تعداد الدم الشامل + سرعة الترسيب", "CBC & ESR Lab Test", "نتيجة خلال ساعتين", 15, 8.0, None),
                ("فحص السكر الصيامي والدهنيات الثلاثية", "Fasting Glucose & Lipid Profile", "فحص دهون الدم والكوليسترول", 20, 16.0, "صيام 10 ساعات قبل الفحص"),
            ],
        },
        {
            "key": "elite_barber",
            "owner": "barber_owner",
            "cat": "barbershops",
            "gov": "zarqa",
            "area": "new-zarqa",
            "name_ar": "صالون النخبة للحلاقة الرجالية - الزرقاء الجديدة",
            "name_en": "Elite Barbershop - New Zarqa",
            "slug": "elite-barbershop-new-zarqa",
            "bio_ar": "أرقى خدمات الحلاقة العصرية، تحديد اللحية بالبخار، وتجهيز العرسان بأدوات معقمة ذات استخدام واحد.",
            "address": "الزرقاء الجديدة، شارع 16، مقابل سيتي مول",
            "landmark": "بجانب حلويات حبيبة الزرقاء",
            "lat": 32.0674,
            "lng": 36.0853,
            "phone": "0773334455",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 2,
            "buffer": 0,
            "featured": True,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"vip_room_available": True, "kids_friendly": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(10, 0), time(22, 0)),
            "break": (time(14, 0), time(14, 30), "استراحة صلاة وغداء"),
            "extra_day": (5, time(14, 0), time(22, 0)),
            "resources": [
                ("معن الكردي", "Maen Al-Kurdi", "حلاق أول وخبير قصات عصرية", "قصات وتدريج + لحية", 1),
                ("ليث الزعبي", "Laith Al-Zoubi", "حلاق متخصص بالعناية بالبشرة", "حلاقة + تنظيف بشرة", 1),
                ("يزن حداد", "Yazan Haddad", "حلاق تنفيذي", "قصات كلاسيكية وأطفال", 1),
            ],
            "services": [
                ("حلاقة شعر + تحديد لحية بالبخار", "Haircut & Hot Towel Beard Trim", "قصة احترافية مع منشفة ساخنة وغسيل شعر", 30, 8.0, None),
                ("حلاقة شعر عصرية (Fade)", "Modern Fade Haircut", "تدريج دقيق وتصفيف كامل", 30, 5.0, None),
                ("باقة VIP حلاقة + تنظيف بشرة بالبخار", "VIP Grooming & Facial Steam", "جلسة عناية متكاملة مع ماسك الفحم والبخار", 60, 15.0, None),
            ],
        },
        {
            "key": "basha_salon",
            "owner": "owner_salon_basha",
            "cat": "barbershops",
            "gov": "amman",
            "area": "sweifieh",
            "name_ar": "صالون الباشا للعناية بالرجل - الصويفية",
            "name_en": "Al-Basha Men's Grooming - Sweifieh",
            "slug": "al-basha-grooming-sweifieh",
            "bio_ar": "تجربة حلاقة فاخرة في قلب الصويفية مع خدمات العناية بالبشرة والشعر للرجال.",
            "address": "الصويفية، شارع الوكالات، مجمع البركة الطابق الأرضي",
            "landmark": "قرب جاليريا مول",
            "lat": 31.9549,
            "lng": 35.8624,
            "phone": "0778889900",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 2,
            "buffer": 5,
            "featured": False,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"vip_room_available": True, "kids_friendly": False},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(11, 0), time(21, 30)),
            "break": (time(15, 0), time(15, 30), "استراحة"),
            "extra_day": None,
            "resources": [
                ("وسام حداد", "Wissam Haddad", "خبير تصفيف الشعر", "قصات رجالية", 1),
                ("أنس الغرايبة", "Anas Al-Gharaibeh", "أخصائي عناية باللحية", "تشذيب وتنظيف", 1),
            ],
            "services": [
                ("حلاقة شعر ولحية فاخرة", "Executive Hair & Beard", "تشمل غسيل شعر ومساج كتف", 40, 12.0, None),
                ("حلاقة شعر فقط", "Haircut Only", "تصفيف كامل بمستحضرات طبيعية", 30, 8.0, None),
            ],
        },
        {
            "key": "rose_beauty",
            "owner": "owner_rose",
            "cat": "beauty-salons",
            "gov": "amman",
            "area": "tla-al-ali",
            "name_ar": "مركز روز بيوتي للتجميل والعناية - تلاع العلي",
            "name_en": "Rose Beauty & Care Center - Tla' Al-Ali",
            "slug": "rose-beauty-tla-al-ali",
            "bio_ar": "مركز متخصص بالعناية بالبشرة والشعر والأظافر للسيدات بخصوصية عالية وأحدث أجهزة الهيدرافيشال.",
            "address": "تلاع العلي، شارع المدينة المنورة، عمارة 114",
            "landmark": "قرب مستشفى ابن الهيثم",
            "lat": 31.9846,
            "lng": 35.8705,
            "phone": "0799991122",
            "booking_mode": BookingMode.MANUAL_APPROVAL.value,
            "cancel_h": 6,
            "buffer": 10,
            "featured": True,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"target_gender": "سيدات فقط", "private_suites": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(10, 0), time(19, 30)),
            "break": (time(14, 0), time(14, 30), "استراحة"),
            "extra_day": None,
            "resources": [
                ("أمل الخصاونة", "Amal Al-Khasawneh", "خبيرة العناية بالبشرة", "هيدرافيشال وتنظيف عميق", 1),
                ("نور السعدي", "Nour Al-Saadi", "أخصائية تصفيف وعناية بالشعر", "علاج كيراتين وتصفيف", 1),
            ],
            "services": [
                ("جلسة هيدرافيشال وتنظيف بشرة عميق", "HydraFacial Deep Cleansing", "ترطيب وتنقية المسام مع قناع الكولاجين", 45, 35.0, "عدم وضع مكياج قبل الجلسة"),
                ("علاج الشعر بالبروتين والترطيب العميق", "Hair Protein & Spa Treatment", "جلسة تغذية ولمعان للشعر", 60, 45.0, None),
            ],
        },
        {
            "key": "lavender_spa",
            "owner": "owner_lavender",
            "cat": "beauty-salons",
            "gov": "amman",
            "area": "jubaiha",
            "name_ar": "مركز لافندر سبا والعناية بالبشرة - الجبيهة",
            "name_en": "Lavender Spa & Skincare - Jubaiha",
            "slug": "lavender-spa-jubaiha",
            "bio_ar": "جلسات استرخاء وعناية متكاملة بالبشرة بأجواء هادئة ومستحضرات طبيعية.",
            "address": "الجبيهة، شارع ياجوز، بجانب إشارة المنهل",
            "landmark": "قرب الجامعة الأردنية",
            "lat": 32.0252,
            "lng": 35.8726,
            "phone": "0791239876",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 4,
            "buffer": 10,
            "featured": False,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"target_gender": "سيدات فقط", "private_suites": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(10, 0), time(19, 0)),
            "break": None,
            "extra_day": None,
            "resources": [
                ("لينا الدباس", "Lina Al-Dabbas", "أخصائية سبا وبشرة", "جلسات استرخاء وبشرة", 1),
            ],
            "services": [
                ("جلسة عناية بالبشرة وتفتيح", "Skin Brightening Facial", "تنظيف وتقشير لطيف", 45, 28.0, None),
                ("جلسة استرخاء بالزيوت العطرية", "Aromatherapy Spa Session", "تدليك علاجي مريح", 60, 32.0, None),
            ],
        },
        {
            "key": "mohtarif_auto",
            "owner": "owner_auto_zarqa",
            "cat": "auto-maintenance",
            "gov": "zarqa",
            "area": "autostrad",
            "name_ar": "مركز المحترف لصيانة السيارات والهايبرد - شارع الأوتوستراد",
            "name_en": "Al-Mohtarif Auto & Hybrid Center - Autostrad",
            "slug": "al-mohtarif-auto-autostrad",
            "bio_ar": "صيانة ميكانيكية وكهربائية متخصصة لسيارات الهايبرد والكهرباء والبنزين مع فحص كمبيوتر أصلي.",
            "address": "الزرقاء، شارع الأوتوستراد، المنطقة الحرفية الحديثة",
            "landmark": "مقابل محطة توتال الأوتوستراد",
            "lat": 32.0365,
            "lng": 36.0680,
            "phone": "0785554433",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 3,
            "buffer": 10,
            "featured": True,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"vehicle_type": ["بنزين", "هايبرد", "كهرباء"], "computer_diagnostics": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(8, 30), time(17, 30)),
            "break": (time(13, 0), time(13, 45), "استراحة الغداء"),
            "extra_day": None,
            "resources": [
                ("رافع فحص الهايبرد 1", "Hybrid Bay 1 - Eng. Samer", "مهندس فحص وبطاريات هايبرد", "هايبرد وكهرباء", 1),
                ("قسم الميكانيك والكمبيوتر 2", "Diagnostics Bay 2", "فحص كمبيوتر وصيانة دورية", "ميكانيك عام", 1),
            ],
            "services": [
                ("فحص كمبيوتر شامل + تقرير مطبوع", "Full Computer Diagnostics", "قراءة أعطال جميع الأنظمة والبطارية", 45, 15.0, "يرجى إحضار رخصة السيارة"),
                ("صيانة دورية (غيار زيت + فلاتر + فحص بريك)", "Periodic Oil & Brake Service", "فحص 30 نقطة أمان وتبديل زيوت أصلية", 60, 25.0, None),
                ("فحص وتنظيف بطارية ونظام تبريد الهايبرد", "Hybrid Battery & Cooling Service", "فحص خلايا البطارية وتنظيف مروحة التبريد", 90, 40.0, None),
            ],
        },
        {
            "key": "golden_star_auto",
            "owner": "owner_auto_bayader",
            "cat": "auto-maintenance",
            "gov": "amman",
            "area": "al-bayader",
            "name_ar": "ورشة النجم الذهبي لصيانة المركبات - البيادر",
            "name_en": "Golden Star Auto Care - Al-Bayader",
            "slug": "golden-star-auto-bayader",
            "bio_ar": "مركز فحص قبل الشراء، ميزان ستيرنج، وصيانة سريعة في المنطقة الصناعية بالبيادر.",
            "address": "البيادر الصناعية، شارع الصناعة الرئيسي",
            "landmark": "قرب دوار البيادر",
            "lat": 31.9502,
            "lng": 35.8390,
            "phone": "0774443322",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 2,
            "buffer": 5,
            "featured": False,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"vehicle_type": ["بنزين", "هايبرد", "ديزل"], "computer_diagnostics": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(8, 30), time(17, 0)),
            "break": (time(13, 0), time(13, 30), "استراحة"),
            "extra_day": None,
            "resources": [
                ("رافع الفحص الشامل A", "Inspection Bay A", "فحص بودي وميكانيك قبل الشراء", "فحص شامل", 1),
            ],
            "services": [
                ("فحص سيارة شامل قبل الشراء", "Pre-Purchase Full Inspection", "فحص شاصي، محرك، جير، وكمبيوتر", 60, 35.0, None),
                ("ميزان ستيرنج وإطارات بالليزر", "Laser Wheel Alignment", "تضبيط زوايا العجلات الأربعة", 45, 18.0, None),
            ],
        },
        {
            "key": "afaq_academy",
            "owner": "owner_afaq",
            "cat": "training-consulting",
            "gov": "amman",
            "area": "mecca-street",
            "name_ar": "أكاديمية آفاق للتدريب والاستشارات - شارع مكة",
            "name_en": "Afaq Training & Consulting Academy - Mecca St.",
            "slug": "afaq-academy-mecca-street",
            "bio_ar": "استشارات ريادة الأعمال، التحضير لاختبارات اللغة الإنجليزية IELTS، وورش البرمجة والإدارة.",
            "address": "شارع مكة، مجمع الحسيني للأعمال الطابق 4",
            "landmark": "قرب مكة مول",
            "lat": 31.9749,
            "lng": 35.8479,
            "phone": "0798887766",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 12,
            "buffer": 10,
            "featured": True,
            "status": ProviderStatus.APPROVED.value,
            "meta": {"session_format": "هجين", "certificate_issued": True},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(10, 0), time(20, 0)),
            "break": (time(14, 30), time(15, 0), "استراحة"),
            "extra_day": None,
            "resources": [
                ("د. ناصر الفاعوري", "Dr. Nasser Al-Faouri", "مستشار تطوير الأعمال والريادة", "استشارات أعمال", 1),
                ("قاعة الاختبارات والتدريب 1", "Assessment & Workshop Room 1", "اختبارات تحديد مستوى وجلسات جماعية", "لغات وتدريب", 2),
            ],
            "services": [
                ("جلسة استشارة تطوير أعمال ومشاريع ناشئة", "Startup & Business Strategy Consult", "دراسة جدوى أولية وخطة إطلاق", 60, 30.0, None),
                ("اختبار تحديد مستوى لغة إنجليزية + IELTS", "English & IELTS Placement Session", "اختبار محادثة وتقييم فوري", 45, 15.0, None),
            ],
        },
        {
            "key": "irbid_eye_pending",
            "owner": "owner_irbid_eye",
            "cat": "medical-clinics",
            "gov": "irbid",
            "area": "irbid-downtown",
            "name_ar": "عيادة الرعاية الحديثة للعيون - وسط إربد",
            "name_en": "Modern Eye Care Clinic - Irbid",
            "slug": "modern-eye-care-irbid",
            "bio_ar": "فحص النظر الرقمي، متابعة شبكية العين لمرضى السكري، وتصحيح البصر.",
            "address": "إربد، شارع السينما، عمارة الأمل الطابق 3",
            "landmark": "قرب دوار الساعة",
            "lat": 32.5568,
            "lng": 35.8469,
            "phone": "0793216540",
            "booking_mode": BookingMode.INSTANT_CONFIRM.value,
            "cancel_h": 3,
            "buffer": 5,
            "featured": False,
            "status": ProviderStatus.PENDING_REVIEW.value,
            "meta": {"insurance_accepted": ["نقابة الأطباء"], "parking_available": False},
            "work_days": [0, 1, 2, 3, 4, 6],
            "hours": (time(9, 30), time(17, 30)),
            "break": None,
            "extra_day": None,
            "resources": [
                ("د. حسام بني هاني", "Dr. Hussam Bani Hani", "أخصائي طب وجراحة العيون", "طب العيون", 1),
            ],
            "services": [
                ("فحص نظر وشبكية شامل", "Comprehensive Eye & Retina Exam", "فحص ضغط العين وقاع الشبكية", 30, 20.0, None),
            ],
        },
    ]

    prov_map: dict[str, Provider] = {}
    res_map: dict[str, list[Resource]] = {}
    svc_map: dict[str, list[Service]] = {}

    for spec in providers_spec:
        owner = user_map[spec["owner"]]
        cat = cat_map[spec["cat"]]
        gov = gov_map[spec["gov"]]
        area = area_map[spec["area"]]

        p = Provider(
            owner_user_id=owner.id,
            category_id=cat.id,
            governorate_id=gov.id,
            area_id=area.id,
            name_ar=spec["name_ar"],
            name_en=spec["name_en"],
            slug=spec["slug"],
            bio_ar=spec["bio_ar"],
            address_text_ar=spec["address"],
            landmark_ar=spec["landmark"],
            latitude=spec["lat"],
            longitude=spec["lng"],
            phone_primary=normalize_jordan_phone(spec["phone"]),
            phone_whatsapp=normalize_jordan_phone(spec["phone"]),
            rating_avg=4.8,
            rating_count=0,
            booking_mode=spec["booking_mode"],
            cancellation_window_hours=spec["cancel_h"],
            max_advance_booking_days=30,
            buffer_minutes_between_slots=spec["buffer"],
            metadata_json=spec["meta"],
            status=spec["status"],
            is_featured=spec["featured"],
        )
        session.add(p)
        await session.flush()
        prov_map[spec["key"]] = p

        p_resources: list[Resource] = []
        for r_ar, r_en, r_title, r_spec, cap in spec["resources"]:
            r = Resource(
                provider_id=p.id,
                name_ar=r_ar,
                name_en=r_en,
                title_ar=r_title,
                specialty_ar=r_spec,
                capacity_per_slot=cap,
                is_active=True,
            )
            session.add(r)
            await session.flush()
            p_resources.append(r)
        res_map[spec["key"]] = p_resources

        p_services: list[Service] = []
        for s_ar, s_en, s_desc, s_dur, s_price, s_prep in spec["services"]:
            s = Service(
                provider_id=p.id,
                name_ar=s_ar,
                name_en=s_en,
                description_ar=s_desc,
                duration_minutes=s_dur,
                price_jod=s_price,
                prep_instructions_ar=s_prep,
                is_active=True,
            )
            session.add(s)
            await session.flush()
            p_services.append(s)
        svc_map[spec["key"]] = p_services

        # Link every resource to every service of that provider
        for r in p_resources:
            for s in p_services:
                session.add(ResourceService(resource_id=r.id, service_id=s.id))

        await add_schedule_pattern(
            provider_id=p.id,
            working_days=spec["work_days"],
            start_t=spec["hours"][0],
            end_t=spec["hours"][1],
            break_range=spec["break"],
            extra_day=spec["extra_day"],
        )

    # 6. Add a sample blocked period on one provider 4 days ahead (e.g. maintenance/conference)
    now_amman = get_amman_now()
    today = now_amman.date()

    # Find next non-Friday date for scheduling sample appointments reliably
    def next_workday(start_d: date, offset_days: int) -> date:
        d = start_d + timedelta(days=offset_days)
        while to_jordan_day_of_week(d) == 5:  # Skip Friday (5)
            d += timedelta(days=1)
        return d

    day_past_1 = today - timedelta(days=2)
    day_past_2 = today - timedelta(days=1)
    day_today_or_next = today if to_jordan_day_of_week(today) != 5 else next_workday(today, 1)
    day_tomorrow = next_workday(today, 1)
    day_after = next_workday(today, 2)
    block_day = next_workday(today, 4)

    session.add(
        BlockedPeriod(
            provider_id=prov_map["shifa"].id,
            resource_id=res_map["shifa"][0].id,
            start_datetime=datetime.combine(block_day, time(10, 0)),
            end_datetime=datetime.combine(block_day, time(12, 0)),
            reason_ar="مؤتمر طبي تخصصي - د. سارة العجلوني",
        )
    )

    # 7. Seed Realistic Appointments (Completed + Reviews, Today's Queue, Upcoming for Customer)
    customer = user_map["customer"]

    sample_appointments = [
        # Past completed appointments with verified reviews
        ("MWD-2026-10001", "shifa", 0, 0, customer.id, customer.full_name, customer.phone,
         day_past_1, time(10, 0), time(10, 30), 30, 25.0, AppointmentStatus.COMPLETED.value,
         AppointmentSource.WEB.value, 5, "دقة عالية في المواعيد واهتمام رائع من د. سارة."),
        ("MWD-2026-10002", "shifa", 1, 1, None, "أحمد سليمان العبداللات", "0792345678",
         day_past_2, time(11, 0), time(11, 20), 20, 15.0, AppointmentStatus.COMPLETED.value,
         AppointmentSource.WEB.value, 5, "حجز فوري بدون أي انتظار، تجربة ممتازة."),
        ("MWD-2026-10003", "deqqa_lab", 0, 0, customer.id, customer.full_name, customer.phone,
         day_past_1, time(8, 30), time(8, 50), 20, 38.0, AppointmentStatus.COMPLETED.value,
         AppointmentSource.WEB.value, 5, "التزام تام بالوقت والنتائج وصلت بنفس اليوم."),
        ("MWD-2026-10004", "elite_barber", 0, 0, None, "عمر خالد المومني", "0776543210",
         day_past_2, time(17, 0), time(17, 30), 30, 8.0, AppointmentStatus.COMPLETED.value,
         AppointmentSource.WEB.value, 5, "أفضل صالون في الزرقاء الجديدة، نظافة وتعقيم."),
        ("MWD-2026-10005", "ibtisama", 0, 0, None, "ليلى محمد الشعلان", "0798765432",
         day_past_2, time(12, 0), time(12, 30), 30, 25.0, AppointmentStatus.COMPLETED.value,
         AppointmentSource.WEB.value, 5, "عيادة راقية جداً وخدمة احترافية."),
        ("MWD-2026-10006", "mohtarif_auto", 0, 0, None, "حسام يوسف الزعبي", "0781234567",
         day_past_1, time(10, 0), time(10, 45), 45, 15.0, AppointmentStatus.COMPLETED.value,
         AppointmentSource.WALK_IN_PANEL.value, 5, "فحص هايبرد دقيق وتقرير واضح."),
        ("MWD-2026-10007", "rose_beauty", 0, 0, None, "دانا سامي أبو الرب", "0795559988",
         day_past_2, time(15, 0), time(15, 45), 45, 35.0, AppointmentStatus.COMPLETED.value,
         AppointmentSource.WEB.value, 5, "خصوصية تامة ونتائج مبهرة."),

        # Today / Next workday queue for clinics & salons
        ("MWD-2026-20001", "shifa", 0, 0, None, "منى إبراهيم الدعجة", "0791122334",
         day_today_or_next, time(9, 30), time(10, 0), 30, 25.0, AppointmentStatus.COMPLETED.value,
         AppointmentSource.WEB.value, None, None),
        ("MWD-2026-20002", "shifa", 0, 2, None, "خليل عبد الله بني صخر", "0782233445",
         day_today_or_next, time(10, 30), time(11, 0), 30, 20.0, AppointmentStatus.CHECKED_IN.value,
         AppointmentSource.WEB.value, None, None),
        ("MWD-2026-20003", "shifa", 1, 1, None, "رنا محمود القيسي", "0773344556",
         day_today_or_next, time(11, 30), time(11, 50), 20, 15.0, AppointmentStatus.CONFIRMED.value,
         AppointmentSource.WALK_IN_PANEL.value, None, None),
        ("MWD-2026-20004", "shifa", 0, 0, None, "بلال تيسير الجبور", "0794455667",
         day_today_or_next, time(16, 0), time(16, 30), 30, 25.0, AppointmentStatus.CONFIRMED.value,
         AppointmentSource.WEB.value, None, None),
        ("MWD-2026-20005", "amal_rehab", 0, 0, None, "سامي علي الشطناوي", "0795566778",
         day_today_or_next, time(15, 0), time(15, 45), 45, 22.0, AppointmentStatus.PENDING.value,
         AppointmentSource.WEB.value, None, None),
        ("MWD-2026-20006", "elite_barber", 0, 0, None, "حمزة عادل الرواشدة", "0776677889",
         day_today_or_next, time(18, 0), time(18, 30), 30, 8.0, AppointmentStatus.CONFIRMED.value,
         AppointmentSource.WEB.value, None, None),
        ("MWD-2026-20007", "deqqa_lab", 0, 0, None, "نادية حسن الطوباسي", "0787788990",
         day_today_or_next, time(9, 0), time(9, 20), 20, 38.0, AppointmentStatus.CHECKED_IN.value,
         AppointmentSource.WEB.value, None, None),
        ("MWD-2026-20008", "mohtarif_auto", 0, 1, None, "فراس جمال المناصير", "0798899001",
         day_today_or_next, time(14, 0), time(15, 0), 60, 25.0, AppointmentStatus.IN_PROGRESS.value,
         AppointmentSource.MOBILE_API.value, None, None),

        # Upcoming appointments for Demo Customer (Zaid Al-Majali - 0795551234)
        ("MWD-2026-30001", "shifa", 0, 0, customer.id, customer.full_name, customer.phone,
         day_tomorrow, time(11, 0), time(11, 30), 30, 25.0, AppointmentStatus.CONFIRMED.value,
         AppointmentSource.WEB.value, None, None),
        ("MWD-2026-30002", "elite_barber", 1, 0, customer.id, customer.full_name, customer.phone,
         day_after, time(18, 30), time(19, 0), 30, 8.0, AppointmentStatus.CONFIRMED.value,
         AppointmentSource.WEB.value, None, None),
    ]

    for (
        ref, p_key, res_idx, svc_idx, cust_uid, c_name, c_phone,
        a_date, st, et, dur, price, status, src, rating, review_text
    ) in sample_appointments:
        prov = prov_map[p_key]
        res = res_map[p_key][res_idx]
        svc = svc_map[p_key][svc_idx]
        norm_phone = normalize_jordan_phone(c_phone)

        appt = Appointment(
            booking_reference=ref,
            provider_id=prov.id,
            resource_id=res.id,
            service_id=svc.id,
            customer_user_id=cust_uid,
            customer_name=c_name,
            customer_phone=norm_phone,
            customer_notes="يرجى تأكيد التواجد قبل 10 دقائق" if status == AppointmentStatus.CONFIRMED.value else None,
            appointment_date=a_date,
            start_time=st,
            end_time=et,
            total_duration_minutes=dur,
            price_jod=price,
            status=status,
            source=src,
            reminder_sent=(status == AppointmentStatus.COMPLETED.value),
        )
        session.add(appt)
        await session.flush()

        session.add(
            AppointmentStatusLog(
                appointment_id=appt.id,
                old_status=None,
                new_status=status,
                changed_by_role="system",
                note="بيانات تأسيسية أولية للمنصة",
            )
        )

        if rating is not None:
            session.add(
                Review(
                    appointment_id=appt.id,
                    provider_id=prov.id,
                    customer_name=c_name,
                    rating=rating,
                    comment=review_text,
                )
            )
            prov.rating_avg = float(rating)
            prov.rating_count += 1

        session.add(
            NotificationOutbox(
                appointment_id=appt.id,
                provider_id=prov.id,
                recipient_phone=norm_phone,
                channel="whatsapp",
                event_type="booking_created",
                message_ar=f"مرحباً {c_name}، تم تسجيل موعدك رقم {ref} لدى {prov.name_ar} بتاريخ {a_date} الساعة {st.strftime('%H:%M')}.",
                message_en=f"Hello {c_name}, appointment {ref} at {prov.name_en} on {a_date} at {st.strftime('%H:%M')} has been recorded.",
                delivery_status="delivered",
            )
        )

    # Set clean realistic rating_avg/rating_count defaults for providers with 0 completed seeded reviews
    default_ratings = {
        "amal_rehab": (4.7, 14),
        "hayat_lab": (4.6, 19),
        "basha_salon": (4.8, 22),
        "lavender_spa": (4.7, 11),
        "golden_star_auto": (4.5, 16),
        "afaq_academy": (4.9, 28),
        "irbid_eye_pending": (0.0, 0),
    }
    for k, (r_avg, r_cnt) in default_ratings.items():
        prov_map[k].rating_avg = r_avg
        prov_map[k].rating_count = r_cnt

    # 8. Seed Demo Integration API Key & initial Audit Log
    session.add(
        ApiKey(
            name="Mawaidi Sandbox WhatsApp Bot & Mobile API Key",
            key_prefix=DEMO_API_KEY_RAW[:16],
            key_hash=hash_api_key(DEMO_API_KEY_RAW),
            owner_user_id=user_map["super_admin"].id,
            provider_id=None,
            scopes_json=["read:providers", "read:slots", "write:bookings", "read:bookings"],
            is_active=True,
        )
    )
    session.add(
        AuditLog(
            actor_user_id=user_map["super_admin"].id,
            actor_role=UserRole.SUPER_ADMIN.value,
            action="system.seeded",
            entity_type="platform",
            entity_id="mawaidi-jo",
            summary_ar="تهيئة قاعدة بيانات مواعيدي الأردن ببيانات 12 محافظة و13 مزود خدمة",
            summary_en="Initialized Mawaidi JO database with 12 governorates and 13 providers",
            payload_json={"governorates": 12, "providers": len(providers_spec)},
        )
    )

    await session.commit()
