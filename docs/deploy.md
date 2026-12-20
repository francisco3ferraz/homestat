# Running Homestat at home

Homestat runs on an old laptop that stays on in the house, with Docker, and is reached from outside only through Tailscale. Nothing is exposed to the internet.

## Prepare the laptop

1. Install a Linux server distribution, such as Debian or Ubuntu Server. Without a desktop it leaves an old laptop's memory to the database, and Docker Engine starts at boot with nobody logged in, which Docker Desktop on Windows or macOS does not.
2. Keep it running with the lid closed. In `/etc/systemd/logind.conf` set `HandleLidSwitch=ignore`, `HandleLidSwitchExternalPower=ignore` and `HandleLidSwitchDocked=ignore`, then `sudo systemctl restart systemd-logind`. Turn off sleep altogether with `sudo systemctl mask sleep.target suspend.target hibernate.target hybrid-sleep.target`.
3. Leave it plugged in. The battery then rides out short power cuts, so the home keeps being watched. An old battery may be swollen: if the case bulges, take the battery out and run the laptop on the charger alone.
4. Connect it to the router by cable if it has an Ethernet port. Wi-Fi works, but a cable is steadier for the Devices that report to it.
5. Install Docker Engine and Git, and make Docker start at boot: `sudo systemctl enable docker`.

The first `docker compose up --build` compiles the backend and the dashboard, which takes a while on an old laptop. Later starts reuse the built images.

## Start it

1. Clone the repository and create the credentials file:

   ```sh
   git clone <this repository> homestat && cd homestat
   cp .env.example .env
   ```

2. Fill in `.env`: the admin password and the two broker passwords, each a long random string (`openssl rand -base64 24`), `DEVICE_BACKEND_URL`, the laptop's LAN address with port 8080, where Devices download updates, and `HOME_TIMEZONE`, the home's timezone, such as `Europe/Lisbon`. Leave `NOTIFIER_CHANNEL=callmebot` to send real WhatsApp messages. `.env` is ignored by Git, so it stays on this machine.
3. Start it:

   ```sh
   docker compose up -d --build
   ```

   Leave out the simulator profile: it would add a fake home's Devices to the real one.

4. Check it is up with `curl localhost:8080/health`. The laptop has no browser, and the dashboard's login only works over HTTPS from anywhere else, so open the dashboard once Tailscale serves it (below), and log in as `admin` with `ADMIN_PASSWORD`.

Every container restarts after a crash or a reboot, unless stopped with `docker compose stop`. The database and the broker keep their data in the `timescaledb-data` and `mosquitto-data` volumes, which survive `docker compose down` and rebuilds; only `docker compose down -v` deletes them.

To update, pull and rebuild: `git pull && docker compose up -d --build`. The backend migrates the database as it starts.

## Connect Devices

Devices connect to the broker on port 1883 of the laptop, from the home network, with the username `device` and `MQTT_DEVICE_PASSWORD`. Give the laptop a fixed address on the router (a DHCP reservation) so Devices keep finding it, and don't forward any port on the router. Each Device appears on the dashboard as Unassigned until it is placed in a Room.

## Reach it over Tailscale

The dashboard's session cookie is only sent over HTTPS (or to localhost), so it is reached through `tailscale serve`, which gives the laptop an HTTPS address inside your tailnet.

1. Install Tailscale on the laptop and run `tailscale up`.
2. In the Tailscale admin console, under DNS, turn on MagicDNS and HTTPS certificates.
3. On the laptop, serve the dashboard in the background:

   ```sh
   tailscale serve --bg 8080
   ```

   It prints the address, `https://<machine>.<tailnet>.ts.net`, and keeps serving across reboots. `tailscale serve status` shows it again; `tailscale serve --https=443 off` stops it.

4. Install the Tailscale app on each phone or computer that should see the dashboard, log in to the same tailnet, and open that address.

Use `tailscale serve`, not `tailscale funnel`: funnel would put the dashboard on the public internet.

## Add each Person for WhatsApp

Notifications go through CallMeBot, which sends a WhatsApp message only to someone who has opted in and holds their own API key. Each Person does this once, from their own phone:

1. Open CallMeBot's WhatsApp page, https://www.callmebot.com/blog/free-api-whatsapp-messages/, and add the bot's phone number it shows to their contacts.
2. Send that contact the WhatsApp message `I allow callmebot to send me messages`.
3. Wait for the reply with their API key; it can take a few minutes.

Then, on the dashboard, add the Person with their WhatsApp number in international form (e.g. `+34 612 345 678`) and that API key, tick the Rooms they want to hear about, and tick Admin for whoever should also hear about Devices going offline. Press "Send test Notification": it should arrive on their phone and show as Sent in the Notification log. If it shows as Failed, the log says what CallMeBot answered; usually the number or the key is wrong, or the opt-in message was never sent.
