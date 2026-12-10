# Notifications go out on WhatsApp via CallMeBot

Persons are notified on WhatsApp through CallMeBot. It is free and needs no business account, but it is unofficial and rate-limited, and every Person must opt in once to get their own API key. That is acceptable for a single household. To make the flakiness visible, every Notification is stored with its delivery status and retried with backoff. The channel sits behind a Notifier seam, so moving to Twilio SMS or the Meta WhatsApp Cloud API later only replaces one adapter.

## Considered Options

- **Twilio SMS**: most reliable, but costs per message.
- **Meta WhatsApp Cloud API**: official, but needs business verification and approved message templates.
- **Telegram**: free, but identifies people by chat ID rather than phone number.
