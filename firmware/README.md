# Homestat firmware

Firmware for an ESP32-WROOM-32E Device, in C on ESP-IDF v5.5 ([ADR 0005](../docs/adr/0005-firmware-in-c-on-esp-idf.md)). It speaks the [MQTT contract](../contract/README.md). On boot it logs its Device ID: its MAC address as 12 lowercase hex digits. It then joins the Wi-Fi, connects to the broker as `device` with its Device ID as client ID, and announces its SHT31 and goes online, again on every reconnect. Once its clock is set from `pool.ntp.org` it publishes a Reading of temperature and humidity every 30 s; a Reading due while it is disconnected is dropped. For now the values are a fixed 25.0 °C and 50.0 %, not a real sensor read.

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

`esp-clang` brings the `clang-format` the checks use. On Linux the installer leaves cmake and ninja to the system, and this installs ESP-IDF's own instead. Each new shell needs ESP-IDF on its path before building or running `scripts/check.sh firmware`:

```sh
. ~/esp/esp-idf/export.sh
```

To flash over USB, your user must be in the `uucp` group (`sudo usermod -aG uucp $USER`, then log in again).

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

`scripts/check.sh firmware` checks the formatting (`clang-format -i` fixes it), runs the core's tests on the PC and builds the firmware. `test/run.sh` runs only the core's tests, in seconds, for a red-green loop; it needs `IDF_PATH` (for Unity), not the whole exported ESP-IDF.
