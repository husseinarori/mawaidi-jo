export type UserRole = "super_admin" | "provider_owner" | "provider_staff" | "customer";

export interface User {
  id: number;
  full_name: string;
  phone: string;
  phone_local: string;
  email: string | null;
  role: UserRole;
  is_active: boolean;
  is_verified: boolean;
  provider_id: number | null;
  provider_name_ar: string | null;
  provider_name_en: string | null;
}

export interface TokenResponse {
  access_token: string;
  refresh_token: string;
  token_type: string;
  user: User;
}

export interface DemoAccount {
  role_key: "customer" | "clinic_owner" | "barber_owner" | "lab_manager" | "super_admin";
  label_ar: string;
  label_en: string;
  phone: string;
  email: string;
  password: string;
  role: UserRole;
  provider_name_ar: string | null;
}

export interface Area {
  id: number;
  governorate_id: number;
  name_ar: string;
  name_en: string;
  slug: string;
  provider_count: number;
}

export interface Governorate {
  id: number;
  name_ar: string;
  name_en: string;
  slug: string;
  sort_order: number;
  provider_count: number;
  areas: Area[];
}

export interface CategoryField {
  id: number;
  field_key: string;
  label_ar: string;
  label_en: string;
  field_type: string;
  options_json: string[] | null;
  is_required: boolean;
}

export interface Category {
  id: number;
  name_ar: string;
  name_en: string;
  slug: string;
  icon: string;
  color_hex: string;
  description_ar: string;
  requires_prep_instructions: boolean;
  default_slot_duration_min: number;
  sort_order: number;
  active_provider_count: number;
  fields: CategoryField[];
}

export interface NextAvailable {
  date: string;
  start_time: string;
  end_time: string;
  resource_id: number;
  resource_name_ar: string;
  resource_name_en: string;
  service_id: number | null;
  service_name_ar: string | null;
  label_ar: string;
  label_en: string;
}

export interface Service {
  id: number;
  provider_id: number;
  name_ar: string;
  name_en: string;
  description_ar: string;
  duration_minutes: number;
  price_jod: number | null;
  prep_instructions_ar: string | null;
  is_active: boolean;
}

export interface Resource {
  id: number;
  provider_id: number;
  name_ar: string;
  name_en: string;
  title_ar: string;
  specialty_ar: string;
  avatar_url: string | null;
  capacity_per_slot: number;
  is_active: boolean;
  service_ids: number[];
}

export interface ScheduleBreak {
  id?: number;
  break_start: string;
  break_end: string;
  label_ar: string;
}

export interface WeeklySchedule {
  id?: number;
  resource_id: number | null;
  day_of_week: number;
  start_time: string;
  end_time: string;
  is_working_day: boolean;
  breaks: ScheduleBreak[];
}

export interface Review {
  id: number;
  customer_name: string;
  rating: number;
  comment: string | null;
  created_at: string;
}

export interface ProviderCard {
  id: number;
  name_ar: string;
  name_en: string;
  slug: string;
  bio_ar: string;
  address_text_ar: string;
  landmark_ar: string;
  category_id: number;
  category_name_ar: string;
  category_name_en: string;
  category_slug: string;
  category_color: string;
  governorate_id: number;
  governorate_name_ar: string;
  governorate_name_en: string;
  area_id: number;
  area_name_ar: string;
  area_name_en: string;
  phone_primary: string;
  phone_whatsapp: string | null;
  rating_avg: number;
  rating_count: number;
  booking_mode: "instant_confirm" | "manual_approval";
  is_featured: boolean;
  price_min_jod: number | null;
  price_max_jod: number | null;
  services_count: number;
  resources_count: number;
  metadata_json: Record<string, unknown>;
  next_available: NextAvailable | null;
}

export interface ProviderDetail extends ProviderCard {
  latitude: number | null;
  longitude: number | null;
  cancellation_window_hours: number;
  max_advance_booking_days: number;
  buffer_minutes_between_slots: number;
  status: string;
  services: Service[];
  resources: Resource[];
  weekly_schedules: WeeklySchedule[];
  reviews: Review[];
}

export interface ProviderListResponse {
  items: ProviderCard[];
  total: number;
  page: number;
  page_size: number;
  total_pages: number;
}

export interface SlotResource {
  id: number;
  name_ar: string;
  name_en: string;
  title_ar: string;
  capacity_per_slot: number;
  remaining_capacity: number;
}

export interface TimeSlot {
  start_time: string;
  end_time: string;
  period: "morning" | "afternoon" | "evening";
  is_peak_hour: boolean;
  available_resources: SlotResource[];
}

export interface SlotsResponse {
  provider_id: number;
  service_id: number;
  duration_minutes: number;
  date: string;
  day_of_week: number;
  is_working_day: boolean;
  slots: TimeSlot[];
  message_ar: string;
  message_en: string;
}

export interface StatusLog {
  id: number;
  old_status: string | null;
  new_status: string;
  changed_by_role: string;
  note: string | null;
  created_at: string;
}

export interface Appointment {
  id: number;
  booking_reference: string;
  provider_id: number;
  provider_name_ar: string;
  provider_name_en: string;
  provider_slug: string;
  provider_address_ar: string;
  provider_area_ar: string;
  provider_governorate_ar: string;
  provider_phone: string;
  provider_whatsapp: string | null;
  resource_id: number;
  resource_name_ar: string;
  resource_name_en: string;
  resource_title_ar: string;
  service_id: number;
  service_name_ar: string;
  service_name_en: string;
  prep_instructions_ar: string | null;
  customer_name: string;
  customer_phone: string;
  customer_phone_local: string;
  customer_notes: string | null;
  appointment_date: string;
  start_time: string;
  end_time: string;
  total_duration_minutes: number;
  price_jod: number | null;
  status: string;
  cancellation_reason: string | null;
  source: string;
  reminder_sent: boolean;
  cancellation_window_hours: number;
  can_cancel: boolean;
  can_reschedule: boolean;
  can_review: boolean;
  review: { id: number; rating: number; comment: string | null; created_at: string } | null;
  status_logs: StatusLog[];
  created_at: string;
}

export interface ProviderDashboardStats {
  provider_id: number;
  provider_name_ar: string;
  provider_name_en: string;
  date: string;
  today_total: number;
  today_confirmed: number;
  today_pending: number;
  today_checked_in: number;
  today_in_progress: number;
  today_completed: number;
  today_cancelled: number;
  today_no_show: number;
  utilization_percent: number;
  estimated_revenue_jod: number;
  upcoming_appointments: Appointment[];
  resource_utilization: {
    resource_id: number;
    name_ar: string;
    name_en: string;
    bookings_count: number;
    booked_minutes: number;
  }[];
}

export interface BlockedPeriod {
  id: number;
  provider_id: number;
  resource_id: number | null;
  resource_name_ar: string | null;
  start_datetime: string;
  end_datetime: string;
  reason_ar: string;
}

export interface AdminOverview {
  total_providers: number;
  approved_providers: number;
  pending_providers: number;
  suspended_providers: number;
  total_appointments: number;
  active_appointments: number;
  completed_appointments: number;
  cancelled_appointments: number;
  no_show_appointments: number;
  no_show_rate_percent: number;
  total_customers: number;
  total_notifications_sent: number;
  by_governorate: {
    governorate_id: number;
    name_ar: string;
    name_en: string;
    providers_count: number;
    bookings_count: number;
  }[];
  by_category: {
    category_id: number;
    name_ar: string;
    name_en: string;
    slug: string;
    providers_count: number;
    bookings_count: number;
  }[];
}

export interface AdminProviderSummary {
  id: number;
  name_ar: string;
  name_en: string;
  slug: string;
  category_name_ar: string;
  governorate_name_ar: string;
  area_name_ar: string;
  owner_name: string;
  owner_phone: string;
  status: "pending_review" | "approved" | "suspended";
  is_featured: boolean;
  rating_avg: number;
  rating_count: number;
  booking_mode: string;
  appointments_count: number;
  created_at: string;
}

export interface NotificationOutboxItem {
  id: number;
  appointment_id: number | null;
  provider_id: number | null;
  recipient_phone: string;
  recipient_email: string | null;
  channel: string;
  event_type: string;
  message_ar: string;
  message_en: string;
  delivery_status: string;
  created_at: string;
}

export interface AuditLogItem {
  id: number;
  actor_user_id: number | null;
  actor_role: string;
  action: string;
  entity_type: string;
  entity_id: string | null;
  summary_ar: string;
  summary_en: string;
  payload_json: Record<string, unknown> | null;
  created_at: string;
}

export interface ApiKeyItem {
  id: number;
  name: string;
  key_prefix: string;
  provider_id: number | null;
  scopes_json: string[];
  is_active: boolean;
  last_used_at: string | null;
  created_at: string;
  raw_key?: string;
}
