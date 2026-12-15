# Over-the-air updates trust the home network, not signatures

A Device takes a Firmware Release over plain HTTP from the backend, told where to get it by an MQTT command, and accepts it if its SHA-256 matches the one in the command. The images are not signed. This matches how the platform already trusts the home network: MQTT is plain and unencrypted, only the backend's login may publish update commands, and every image already contains the Wi-Fi and broker passwords. The download URL carries a one-time token per Device and update, so the image, and the passwords in it, can't be fetched freely on the network.

## Considered Options

- **Signed images** (ESP-IDF signed apps, no Secure Boot or eFuse burning): would stop someone on the home network from installing their own firmware. Costs a signing key to keep safe and a signing step in every build.

## Consequences

- Adding signing later means flashing every board once more over USB, because the firmware that checks signatures has to be on the Device before it can refuse an unsigned update.
