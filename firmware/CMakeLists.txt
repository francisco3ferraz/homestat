cmake_minimum_required(VERSION 3.16)

# The home's Wi-Fi and broker settings are kept out of Git. A build without them still succeeds, so the checks can
# build in a fresh clone.
set(SDKCONFIG_DEFAULTS sdkconfig.defaults)
set(secrets ${CMAKE_CURRENT_LIST_DIR}/sdkconfig.secrets)
set(sdkconfig ${CMAKE_CURRENT_LIST_DIR}/sdkconfig)
if(EXISTS ${secrets})
    list(APPEND SDKCONFIG_DEFAULTS sdkconfig.secrets)
    # ESP-IDF reads the defaults only when it creates sdkconfig, so a later edit would be silently ignored.
    if(EXISTS ${sdkconfig} AND ${secrets} IS_NEWER_THAN ${sdkconfig})
        message(FATAL_ERROR "sdkconfig.secrets changed after sdkconfig was created; delete sdkconfig to apply it.")
    endif()
endif()

include($ENV{IDF_PATH}/tools/cmake/project.cmake)
project(homestat)
