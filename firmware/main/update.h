#pragma once

// Over-the-air updates: takes a Firmware Release into the other app slot, and keeps it only once it has proved itself.

// Call first at startup. On a Release's first boot after an update, restarts 5 minutes later unless update_proved has
// been called by then, and the bootloader goes back to the previous Release.
void update_start(void);

// Call whenever the Device has shown it does its job: online at the broker, with a good Reading sent. The first call
// on a new Release keeps it.
void update_proved(void);

// Handles an update command's MQTT payload, data_len bytes of a message of total_len. Downloads and checks the Release
// in a task of its own, then restarts into it. A refused or failed update leaves the Device as it was, and logs why.
void update_on_command(const char *data, int data_len, int total_len);
