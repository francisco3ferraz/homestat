#!/bin/sh
# Builds the password file from the environment on every start, so the
# credentials live in one place (the Compose env) instead of a hashed file.
set -eu
: "${MQTT_DEVICE_PASSWORD:?MQTT_DEVICE_PASSWORD is required}"
: "${MQTT_BACKEND_PASSWORD:?MQTT_BACKEND_PASSWORD is required}"

passwd=/mosquitto/passwd
rm -f "$passwd"
touch "$passwd"
chmod 0700 "$passwd"
mosquitto_passwd -b "$passwd" device "$MQTT_DEVICE_PASSWORD"
mosquitto_passwd -b "$passwd" backend "$MQTT_BACKEND_PASSWORD"
chown mosquitto:mosquitto "$passwd"
mkdir -p /mosquitto/data
chown mosquitto:mosquitto /mosquitto/data

exec mosquitto -c /mosquitto/config/mosquitto.conf
