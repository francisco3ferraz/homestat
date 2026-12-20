# Homestat firmware

Firmware for an ESP32-WROOM-32E Device, in C on ESP-IDF v5.5 ([ADR 0005](../docs/adr/0005-firmware-in-c-on-esp-idf.md)). It speaks the [MQTT contract](../contract/README.md). On boot it logs its Device ID, its MAC address as 12 lowercase hex digits, and the version of the Firmware Release it runs: ESP-IDF's default project version, which `git describe` gives at build time (`v0.3.0-2-g1a2b3c4`, with `-dirty` when built from uncommitted code). It then joins the Wi-Fi, connects to the broker as `device` with its Device ID as client ID, and announces that version and its SHT31 and goes online, again on every reconnect. Once its clock is set from `pool.ntp.org` it publishes a Reading of temperature and humidity every 30 s; a Reading due while it is disconnected is dropped. Each Reading is a single-shot measurement of the SHT31 over I²C. When the SHT31 doesn't answer or its data fails the checksum, the Device logs an error and skips that Reading. It takes new Firmware Releases over the air, as [Update over the air](#update-over-the-air) describes.

| Path | What |
| --- | --- |
| `components/core/` | The pure logic, with no ESP-IDF calls, so it is tested on the PC with gcc |
| `test/` | Unity tests of the core, run by `scripts/check.sh firmware` |
| `test/expected/` | The exact messages the core builds; the contract's Go test also validates them against its schemas |
| `main/` | The ESP-IDF glue, and `Kconfig.projbuild` with the build settings |
| `partitions.csv` | Two app slots plus OTA data, leaving room for over-the-air updates |

## Install ESP-IDF

On Arch Linux, as your own user (no sudo); the tools go in `~/.espressif`:

```sh
mkdir -p ~/esp && cd ~/esp
git clone -b v5.5.7 --recursive --shallow-submodules --depth 1 https://github.com/espressif/esp-idf.git
cd esp-idf && ./install.sh esp32
python tools/idf_tools.py install esp-clang cmake ninja
```

`esp-clang` brings the `clang-format` the checks use. On Linux the installer leaves cmake and ninja to the system, and this installs ESP-IDF's own instead. Each new shell needs ESP-IDF on its path before running `idf.py`; `scripts/check.sh firmware` exports it from `~/esp/esp-idf` by itself:

```sh
. ~/esp/esp-idf/export.sh
```

To flash over USB, your user must be in the `uucp` group (`sudo usermod -aG uucp $USER`, then log in again).

## Wire the SHT31

| SHT31 | ESP32 |
| --- | --- |
| VCC (VIN) | 3V3 |
| GND | GND |
| SDA | GPIO21 |
| SCL | GPIO22 |

GPIO21 and GPIO22 are the defaults; the Configure section below says how to change them. Leave the SHT31's ADDR pin unconnected or tie it to GND, so it answers at 0x44. The ESP32's internal pull-ups are enabled, but they are weak. Most SHT31 breakout boards carry their own pull-ups; a bare sensor needs 4.7 kΩ from SDA and SCL to 3V3.

## Configure

```sh
cp sdkconfig.secrets.example sdkconfig.secrets
```

Fill in the Wi-Fi SSID and password, the broker URI and the device password (`MQTT_DEVICE_PASSWORD` in the platform's `.env`). The build succeeds without them, but a Device flashed with any of them empty logs which ones and stops at startup. `sdkconfig.secrets` is ignored by Git. The build copies it into `sdkconfig` only when it creates that file, so after editing it, delete `sdkconfig`; the build stops until you do. `idf.py menuconfig` (under _Homestat_) changes `sdkconfig` directly, which is also ignored by Git; the I²C pins are there too, GPIO21 (SDA) and GPIO22 (SCL) by default.

## Build, flash and monitor

From this folder:

```sh
idf.py build
idf.py -p /dev/ttyUSB0 flash monitor
```

The monitor shows the serial log, including `Device ID a4cf12b3c4d5`; Ctrl-] leaves it.

The monitor needs a terminal, so a script or an agent captures the log through `script` instead. The monitor resets the board as it starts, so the capture begins at boot. This prints 15 seconds of log without colour codes, kept in `serial.log`:

```sh
timeout 15 script -qec "idf.py -p /dev/ttyUSB0 monitor" serial.log >/dev/null; sed 's/\x1b\[[0-9;]*m//g' serial.log
```

The dev machine has an ESP32 attached at `/dev/ttyUSB0`, with the home's Wi-Fi and broker settings in `sdkconfig.secrets`. To check a ticket's on-board criteria, flash it and capture its log, with the Compose stack (`docker compose up -d --build` from the repo root) as its broker and dashboard.

`scripts/device.sh <device-id>`, from the repo root, shows what the dev stack makes of the board: the backend's view of the Device, the broker's retained announce and status, and its last connections.

## Update over the air

On an update command the Device downloads the Release into the app slot it isn't running from, checks its SHA-256 against the command's and restarts into it. The new Release has 5 minutes from boot to get online and send one good Reading, and then marks itself valid. If it doesn't, or restarts for any reason before that, the bootloader goes back to the previous Release. A Reading needs the clock, so a Device that can't reach `pool.ntp.org` in those 5 minutes goes back too.

### The last USB flash

A Device whose firmware predates over-the-air updates needs one more flash over USB. An update replaces only the app, and going back to the previous Release needs a bootloader built with app rollback on, so flash everything, not just the app:

```sh
rm -f sdkconfig
idf.py -p /dev/ttyUSB0 flash
```

Deleting `sdkconfig` picks up the update settings in `sdkconfig.defaults`, and drops anything set only through `idf.py menuconfig`; the build stops if they are missing.

### Build a Release

Commit first: the dashboard refuses a version ending in `-dirty`, and one that is already uploaded. Then build, and check the version the image carries:

```sh
idf.py reconfigure build
grep project_version build/project_description.json
```

`reconfigure` matters: ESP-IDF reads the version from Git only when it configures, so a plain `idf.py build` can keep an older one.

Upload `build/homestat.bin` on the dashboard's Firmware page and start its Rollout. The image holds the Wi-Fi and broker passwords from `sdkconfig`, so build it with the home's settings and don't share it.

### See why an update was refused

The dashboard shows only that the Device came back on another version, or didn't come back in time. The reason is in the serial log, on the lines tagged `update`. Start the monitor before the Rollout: opening it restarts the board, which makes a Release that hasn't marked itself valid yet go back.

| Log line | What happened |
| --- | --- |
| `Refused an update command: malformed…` or `…is too long` | The command isn't one the contract allows, or its URL is over 255 characters |
| `Ignored an update command` | Another update was still downloading |
| `Refused the update: the download didn't start` | The Device can't reach `DEVICE_BACKEND_URL` (`ESP_ERR_HTTP_CONNECT`), or the link was already used or over 10 minutes old (`File not found(404)` just above) |
| `Refused the update: the download failed` | The connection dropped, the download took over 10 minutes (`ESP_ERR_HTTPS_OTA_IN_PROGRESS`), the file isn't an ESP32 image, or the running Release hasn't marked itself valid yet (`ESP_ERR_OTA_ROLLBACK_INVALID_STATE`) |
| `Refused the update: reading it back failed` | The flash couldn't be read; the board may be failing |
| `Refused the update: not enough memory to start it` | The running Release had too little free memory for the download; restart the Device and try again |
| `Refused the update: its SHA-256 is…` | What arrived isn't what the backend sent |
| `Refused the update: the image isn't bootable` | The image is damaged or incomplete |
| `The last update can't boot` | The bootloader turned the new Release down and started the previous one |
| `This Release sent no good Reading within 5 minutes` | The Release went back by itself; the lines before say what was missing: the broker, the clock or the SHT31 |

After a refusal the Device keeps running its Release, without a restart.

## Checks

`scripts/check.sh firmware` checks the formatting (`clang-format -i` fixes it), runs the core's tests on the PC and builds the firmware. CI has no ESP-IDF, so it runs `scripts/check.sh firmware-host`: the formatting and the core's tests without the build, with PyPI's `clang-format` 19.1.2 and Unity from a sparse clone of ESP-IDF v5.5.7 (`.github/workflows/check.yml`); bump both there when ESP-IDF moves. `test/run.sh` runs only the core's tests, in seconds, for a red-green loop; it needs `IDF_PATH` (for Unity), not the whole exported ESP-IDF.
