-- Someone who may be notified on WhatsApp through CallMeBot, which needs their phone number and their own API key.
create table persons (
    id uuid primary key default gen_random_uuid(),
    name text not null,
    phone text not null,
    api_key text not null,
    is_admin boolean not null default false,
    created_at timestamptz not null default now()
);

-- A Person is notified about each Room they are subscribed to; deleting either ends the Subscription.
create table subscriptions (
    person_id uuid not null references persons (id) on delete cascade,
    room_id uuid not null references rooms (id) on delete cascade,
    primary key (person_id, room_id)
);
