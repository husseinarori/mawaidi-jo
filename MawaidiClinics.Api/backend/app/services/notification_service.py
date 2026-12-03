"""Simulated WhatsApp / SMS / Email notification dispatcher writing to notification_outbox."""

from typing import Optional

from sqlalchemy.ext.asyncio import AsyncSession

from app.core.security import format_local_jordan_phone
from app.models import Appointment, NotificationOutbox, Provider


class NotificationService:
    """Queues and simulates Arabic/English notifications in notification_outbox."""

    @staticmethod
    async def dispatch_booking_event(
        session: AsyncSession,
        event_type: str,
        appointment: Appointment,
        provider: Provider,
        recipient_email: Optional[str] = None,
        channel: str = "whatsapp",
    ) -> NotificationOutbox:
        date_str = appointment.appointment_date.strftime("%Y-%m-%d")
        time_str = appointment.start_time.strftime("%H:%M")
        local_phone = format_local_jordan_phone(appointment.customer_phone)

        if event_type == "booking_created":
            if appointment.status == "confirmed":
                msg_ar = (
                    f"مرحباً {appointment.customer_name}، تم تأكيد موعدك في {provider.name_ar} "
                    f"بتاريخ {date_str} الساعة {time_str}. رقم الحجز: {appointment.booking_reference}"
                )
                msg_en = (
                    f"Hello {appointment.customer_name}, your appointment at {provider.name_en} "
                    f"is confirmed for {date_str} at {time_str}. Ref: {appointment.booking_reference}"
                )
            else:
                msg_ar = (
                    f"مرحباً {appointment.customer_name}، تم استلام طلب موعدك في {provider.name_ar} "
                    f"بتاريخ {date_str} الساعة {time_str} وبانتظار التأكيد. رقم الحجز: {appointment.booking_reference}"
                )
                msg_en = (
                    f"Hello {appointment.customer_name}, your booking request at {provider.name_en} "
                    f"for {date_str} at {time_str} is pending approval. Ref: {appointment.booking_reference}"
                )
        elif event_type == "booking_confirmed":
            msg_ar = (
                f"تم تأكيد موعدك رقم {appointment.booking_reference} لدى {provider.name_ar} "
                f"يوم {date_str} الساعة {time_str}. العنوان: {provider.address_text_ar}"
            )
            msg_en = (
                f"Your appointment {appointment.booking_reference} at {provider.name_en} "
                f"on {date_str} at {time_str} is now confirmed."
            )
        elif event_type == "booking_rescheduled":
            msg_ar = (
                f"تم تعديل موعدك رقم {appointment.booking_reference} لدى {provider.name_ar} "
                f"إلى تاريخ {date_str} الساعة {time_str}."
            )
            msg_en = (
                f"Your appointment {appointment.booking_reference} at {provider.name_en} "
                f"was rescheduled to {date_str} at {time_str}."
            )
        elif event_type == "booking_cancelled":
            msg_ar = (
                f"تم إلغاء الموعد رقم {appointment.booking_reference} لدى {provider.name_ar} "
                f"({date_str} {time_str}). نتمنى رؤيتك قريباً."
            )
            msg_en = (
                f"Appointment {appointment.booking_reference} at {provider.name_en} "
                f"({date_str} {time_str}) has been cancelled."
            )
        elif event_type == "booking_completed":
            msg_ar = (
                f"شكراً لزيارتك {provider.name_ar}! يمكنك الآن تقييم تجربتك للموعد "
                f"{appointment.booking_reference} عبر بوابة مواعيدي الأردن."
            )
            msg_en = (
                f"Thank you for visiting {provider.name_en}! You can now rate appointment "
                f"{appointment.booking_reference} on Mawaidi JO."
            )
        else:
            msg_ar = (
                f"تذكير بموعدك رقم {appointment.booking_reference} لدى {provider.name_ar} "
                f"تاريخ {date_str} الساعة {time_str} ({local_phone})."
            )
            msg_en = (
                f"Reminder for appointment {appointment.booking_reference} at {provider.name_en} "
                f"on {date_str} at {time_str}."
            )

        outbox = NotificationOutbox(
            appointment_id=appointment.id,
            provider_id=provider.id,
            recipient_phone=appointment.customer_phone,
            recipient_email=recipient_email,
            channel=channel,
            event_type=event_type,
            message_ar=msg_ar,
            message_en=msg_en,
            delivery_status="delivered",
        )
        session.add(outbox)
        return outbox
