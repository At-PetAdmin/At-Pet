cmake_minimum_required(VERSION 3.21)
project(AtPet VERSION 1.4.0 LANGUAGES CXX)
# Human-readable version string compiled into the binary (CMake's project VERSION
# must stay numeric; pre-release suffixes live here). The Windows resource keeps
# using PROJECT_VERSION_* for FILEVERSION/PRODUCTVERSION.
set(AT_PET_VERSION_STRING "${PROJECT_VERSION}" CACHE STRING "Human-readable At-Pet version string")
set(AT_PET_FILE_FLAGS "0x0L")
if(AT_PET_VERSION_STRING MATCHES "-")
    set(AT_PET_FILE_FLAGS "VS_FF_PRERELEASE")
endif()

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_AUTOMOC ON)
set(CMAKE_AUTOUIC ON)
set(CMAKE_AUTORCC ON)

find_package(Qt6 6.4 REQUIRED COMPONENTS Widgets Network LinguistTools)

# Compile the bundled sprite sheets once and link their resources into the app/tests.
add_library(at-pet-pets OBJECT assets/default/pet.qrc)
target_link_libraries(at-pet-pets PRIVATE Qt6::Core)

# Build the API once, including under CodeQL tracing, and reuse it in app/tests.
add_library(at-pet-api OBJECT
    app/httpapi.cpp app/httpapi.h
    app/apicredentials.cpp app/apicredentials.h
    app/agentmonitor.cpp app/agentmonitor.h
    app/agentadapters/claude-code/adapter.cpp app/agentadapters/claude-code/adapter.h
    app/agentadapters/opencode-v2/adapter.cpp app/agentadapters/opencode-v2/adapter.h
)
target_link_libraries(at-pet-api PUBLIC Qt6::Network)
if(WIN32)
    target_link_libraries(at-pet-api PUBLIC advapi32)
endif()

set(AT_PET_CHAT_SOURCES
    app/petchat.cpp app/petchat.h
    app/chatsettings.cpp app/chatsettings.h
)

qt_add_executable(at-pet WIN32 MACOSX_BUNDLE
    ${AT_PET_CHAT_SOURCES}
    app/main.cpp
    app/crashreporter.cpp
    app/crashreporter.h
    app/petwindow.cpp
    app/petwindow.h
    app/permissiondialog.cpp
    app/permissiondialog.h
    app/questiondialog.cpp
    app/questiondialog.h
    app/agentregistry.h
    app/agentconnectivity.cpp
    app/agentconnectivity.h
    app/agentdiscovery.cpp app/agentdiscovery.h
    app/petid.h
    app/petcatalog.h app/petconfig.h
    app/petlibrary.cpp app/petlibrary.h
    app/quotepack.cpp
    app/quotepack.h
    app/settingsdialog.cpp
    app/settingsdialog.h
    app/agentsetup.cpp app/agentsetup.h
    app/tokensdialog.cpp app/tokensdialog.h
    app/updateswidget.cpp app/updateswidget.h
    integrations/setup.qrc
    app/theme.cpp app/material.cpp
    app/theme.h
    assets/branding/branding.qrc
)

target_link_libraries(at-pet PRIVATE Qt6::Widgets Qt6::Network at-pet-pets at-pet-api)
target_include_directories(at-pet PRIVATE tests)
if(WIN32)
    set(AT_PET_DESKTOP_LIBS ole32 shell32 uuid version dwmapi crypt32)
    target_sources(at-pet PRIVATE app/agentdesktop_win.cpp app/agentdesktop_win.h)
    target_link_libraries(at-pet PRIVATE advapi32 ${AT_PET_DESKTOP_LIBS})
    configure_file(
        assets/branding/app-icon.rc.in
        "${CMAKE_CURRENT_BINARY_DIR}/app-icon.rc"
        @ONLY
    )
    configure_file(
        assets/branding/app-icon.ico
        "${CMAKE_CURRENT_BINARY_DIR}/app-icon.ico"
        COPYONLY
    )
    target_sources(at-pet PRIVATE "${CMAKE_CURRENT_BINARY_DIR}/app-icon.rc")
endif()
qt_add_translations(at-pet
    TS_FILES translations/at-pet_zh_CN.ts
    RESOURCE_PREFIX "/i18n"
)
target_compile_definitions(at-pet PRIVATE AT_PET_VERSION="${AT_PET_VERSION_STRING}")

install(TARGETS at-pet BUNDLE DESTINATION . RUNTIME DESTINATION bin)

# --- Tests -------------------------------------------------------------------
# Regression tests for user-visible UI state sync (pet context menu / tray <-> Settings dialog):
# Gravity and interface language. Opt in with
# -DAT_PET_BUILD_TESTS=ON so normal builds and the packaging flow are unaffected.
option(AT_PET_BUILD_TESTS "Build the At-Pet QTest regression tests" OFF)

if(AT_PET_BUILD_TESTS)
    find_package(Qt6 6.4 REQUIRED COMPONENTS Test)
    enable_testing()
    qt_add_executable(event-guard tests/tst_eventguard.cpp app/agenteventguard.h)
    target_include_directories(event-guard PRIVATE app)
    target_link_libraries(event-guard PRIVATE Qt6::Core Qt6::Test)
    set_target_properties(event-guard PROPERTIES WIN32_EXECUTABLE FALSE)
    add_test(NAME event-guard COMMAND event-guard)

    # Production sources the SettingsDialog suites need. PetController lives in app/main.cpp
    # and is not linkable on its own, so each suite drives a fake controller instead.
    set(AT_PET_TEST_SOURCES
        ${AT_PET_CHAT_SOURCES}
        app/petlibrary.cpp app/petlibrary.h app/petconfig.h
        app/settingsdialog.cpp
        app/settingsdialog.h
        app/agentsetup.cpp app/agentsetup.h
        app/agentdiscovery.cpp app/agentdiscovery.h
        app/tokensdialog.cpp app/tokensdialog.h
        app/updateswidget.cpp app/updateswidget.h
        integrations/setup.qrc
        app/petwindow.cpp
        app/petwindow.h
        app/quotepack.cpp
        app/quotepack.h
        app/theme.cpp app/material.cpp
        app/theme.h
        app/agentregistry.h
        assets/branding/branding.qrc
    )

    # The UI implementation is identical across suites. Sharing these objects
    # avoids compiling SettingsDialog/PetWindow and their Qt headers eight times.
    add_library(at-pet-test-ui OBJECT ${AT_PET_TEST_SOURCES})
    target_include_directories(at-pet-test-ui PRIVATE app)
    target_compile_definitions(at-pet-test-ui PRIVATE AT_PET_VERSION="${AT_PET_VERSION_STRING}")
    target_link_libraries(at-pet-test-ui PUBLIC Qt6::Widgets Qt6::Network)
    if(WIN32)
        target_sources(at-pet-test-ui PRIVATE app/agentdesktop_win.cpp app/agentdesktop_win.h)
        target_link_libraries(at-pet-test-ui PUBLIC ${AT_PET_DESKTOP_LIBS})
    endif()

    function(at_pet_add_test name source)
        qt_add_executable(${name} tests/${source})
        target_include_directories(${name} PRIVATE app)
        target_compile_definitions(${name} PRIVATE AT_PET_VERSION="${AT_PET_VERSION_STRING}")
        target_link_libraries(${name} PRIVATE Qt6::Widgets Qt6::Test at-pet-pets at-pet-test-ui)
        # Keep tests console programs so QTest's PASS/FAIL output stays visible.
        set_target_properties(${name} PROPERTIES WIN32_EXECUTABLE FALSE)
        if(WIN32)
            configure_file(
                assets/branding/app-icon.rc.in
                "${CMAKE_CURRENT_BINARY_DIR}/app-icon.rc"
                @ONLY
            )
            configure_file(
                assets/branding/app-icon.ico
                "${CMAKE_CURRENT_BINARY_DIR}/app-icon.ico"
                COPYONLY
            )
            target_sources(${name} PRIVATE "${CMAKE_CURRENT_BINARY_DIR}/app-icon.rc")
        endif()
        add_test(NAME ${name} COMMAND ${name})
        set_tests_properties(${name} PROPERTIES ENVIRONMENT "QT_QPA_PLATFORM=offscreen")
    endfunction()

    # One executable per suite: QTEST_MAIN expands to main(), so two suites cannot share one
    # binary.
    at_pet_add_test(gravity-sync tst_gravitysync.cpp)
    at_pet_add_test(event-scheduler tst_eventscheduler.cpp)
    at_pet_add_test(language-sync tst_languagesync.cpp)
    at_pet_add_test(quote-pack tst_quotepack.cpp)
    at_pet_add_test(animation-fallback tst_animationfallback.cpp)
    at_pet_add_test(walk-mirror tst_walkmirror.cpp)
    at_pet_add_test(materials tst_materials.cpp)
    at_pet_add_test(builtin-pets tst_builtinpets.cpp)
    at_pet_add_test(pet-library tst_petlibrary.cpp)
    at_pet_add_test(agent-connectivity tst_agentconnectivity.cpp)
    at_pet_add_test(agent-setup tst_agentsetup.cpp)
    target_sources(agent-connectivity PRIVATE
        app/agentconnectivity.cpp app/agentconnectivity.h
        app/agentmonitor.cpp app/agentmonitor.h
        app/agentadapters/claude-code/adapter.cpp
        app/agentadapters/opencode-v2/adapter.cpp
    )

    # The local HTTP API owns its own trust boundary (Host/Origin checks, no CORS headers,
    # petId validation). Those network sources stay out of AT_PET_TEST_SOURCES so the UI
    # suites above do not compile them.
    function(at_pet_add_http_test name source)
        qt_add_executable(${name} tests/${source})
        target_include_directories(${name} PRIVATE app)
        target_compile_definitions(${name} PRIVATE AT_PET_VERSION="${AT_PET_VERSION_STRING}")
        target_link_libraries(${name} PRIVATE Qt6::Network Qt6::Test at-pet-api)
        if(WIN32)
            target_link_libraries(${name} PRIVATE advapi32)
        endif()
        # QTEST_GUILESS_MAIN runs without a platform plugin, so no QT_QPA_PLATFORM is needed.
        set_target_properties(${name} PROPERTIES WIN32_EXECUTABLE FALSE)
        add_test(NAME ${name} COMMAND ${name})
    endfunction()

    at_pet_add_http_test(http-api-guard tst_httpapiguard.cpp)
    get_target_property(AT_PET_COMPANION_SOURCES at-pet SOURCES)
    qt_add_executable(companion-flow ${AT_PET_COMPANION_SOURCES} tests/companion_cases.h)
    target_include_directories(companion-flow PRIVATE app tests)
    target_compile_definitions(companion-flow PRIVATE AT_PET_COMPANION_TEST AT_PET_VERSION="${AT_PET_VERSION_STRING}")
    target_link_libraries(companion-flow PRIVATE Qt6::Widgets Qt6::Network Qt6::Test at-pet-pets at-pet-api)
    if(WIN32)
        target_link_libraries(companion-flow PRIVATE advapi32 ${AT_PET_DESKTOP_LIBS})
    endif()
    set_target_properties(companion-flow PROPERTIES WIN32_EXECUTABLE FALSE)
    add_test(NAME companion-flow COMMAND companion-flow)
    set_tests_properties(companion-flow PROPERTIES ENVIRONMENT "QT_QPA_PLATFORM=offscreen")

    qt_add_executable(crash-probe tests/crash_probe.cpp app/crashreporter.cpp)
    target_include_directories(crash-probe PRIVATE app)
    target_compile_definitions(crash-probe PRIVATE AT_PET_VERSION="${AT_PET_VERSION_STRING}")
    target_link_libraries(crash-probe PRIVATE Qt6::Core)
    set_target_properties(crash-probe PROPERTIES WIN32_EXECUTABLE FALSE)
    qt_add_executable(crash-reporter tests/tst_crashreporter.cpp app/crashreporter.cpp)
    target_include_directories(crash-reporter PRIVATE app)
    target_compile_definitions(crash-reporter PRIVATE AT_PET_VERSION="${AT_PET_VERSION_STRING}")
    target_link_libraries(crash-reporter PRIVATE Qt6::Core Qt6::Test)
    set_target_properties(crash-reporter PROPERTIES WIN32_EXECUTABLE FALSE)
    add_dependencies(crash-reporter crash-probe)
    add_test(NAME crash-reporter COMMAND crash-reporter)
endif()
