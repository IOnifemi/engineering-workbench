# Lab integration register

Inventory supplied by the owner. Entries describe candidate routes, not detected connections. Record the exact model, revision, firmware, cables, platform, driver, protocol version and a successful identity check per device before enabling its adapter. Keep addresses, serial numbers and local paths outside Git. Do not scan the network or open arbitrary serial ports.

## Compute and software

- Intended primary host is the Ryzen 5 5600, RTX 3070, 32 GB DDR4, Gigabyte B550M AORUS Elite AX V2 machine with MATLAB R2025b, Simulink, MATLAB Online, R, TeXstudio and LaTeX. Target R2025b-compatible exchange files. Keep reports portable via CSV and JSON. Offer R analysis and LaTeX reports later.
- The current session reports i7-6700, about 32 GiB and MATLAB R2026a. Git is available. No .NET SDK listed. No cl, arm-none-eabi-gcc, Arduino CLI, CMake or Rscript found on PATH. This does not rule out private installations. Check the actual build host again. Installed toolbox folders do not prove license access.
- M3 MacBook Air 15-inch with 8 GB and 2019 27-inch iMac are optional offline review hosts. Avoid requiring a GPU or MATLAB for replay. Use MATLAB Online for offline exchange only in the first release.

## Candidate adapters and readiness evidence

| Equipment | Proposed connection and dependencies | Proof required before use |
| --- | --- | --- |
| STM32 Nucleo-L476RG | First controller. ST-LINK for flashing and USB virtual serial for telemetry. STM32CubeIDE or Cube firmware package, Arm compiler and ST-LINK tools | Confirm board jumpers, pin mapping, timer allocation, driver and board identity. Validate timestamps with outputs disabled. See [ST board brief](https://www.st.com/resource/en/data_brief/nucleo-l476rg.pdf) |
| STM32F407G-DISC1 | Second board for real-time plant model. Onboard debug interface and separately verified timer or digital I/O | Confirm revision, available pins and timing budget. Demonstrate loopback and measure worst-case execution before HIL |
| Arduino UNO R3 and R4 WiFi, TI TM4C123GXL Tiva C LaunchPad | Alternate targets or signal fixtures. USB serial where supported. Select matching Arduino board core or TI toolchain and debugger | Qualify one target at a time. Check logic levels, timer resources and numeric precision separately |
| DC motors with encoders and TB6612 | Timer capture and PWM via a board-specific adapter | Identify motor, supply, stall current, driver limits, encoder output type, counts per shaft revolution, gear ratio and direction. Verify independent power cutoff, secure fixture and output-disable behavior before powered testing |
| Siglent SDS1104X-E four-channel 100 MHz scope and SDG1062X dual-channel 60 MHz generator | Start with exported traces. Later verify model-specific SCPI over LAN or USB with compatible VISA backend | Check manuals, firmware, probe ratings, grounding, termination and allowed signal levels. Confirm identity with generator output off. Compare captured timing to board timestamps |
| Breadboards, R/L/C components and op-amps | Optional low-energy analog acquisition reference | Document component values, supply rails and measurement limits. Keep motor power off the breadboard |
| Siemens LOGO! 24CE | Import event exports first. Consider Ethernet Modbus TCP only after confirming order number, firmware, project configuration and LOGO! Soft Comfort availability | Obtain approved tag map, addresses, scaling and scan timing. Compare read-only values to a known trace. Keep PLC supervision separate from motor timing |
| Jetson boards reported as Nano 4 GB and 8 GB, robotic vehicle, RPLIDAR A1, PCA9685, MG996R servos | Verify Jetson module and carrier IDs, JetPack, existing software and wiring first. Candidate paths are network log transfer, LiDAR serial via matching SDK and I2C PWM controller | Replay encoder, steering and LiDAR logs before considering motion. Record clock offsets, servo limits, power budget and communication-loss behavior. Verify the 8 GB module identity before choosing images |
| BCIT dSPACE DS1104 | Optional campus HIL route only | Confirm lab access, host OS, supported MATLAB release, installed dSPACE tools, licenses, breakout and I/O map with BCIT. Do not make home work depend on it |

## Procurement and release gate

No purchases proposed. Increment 1 requires no additional hardware ($0). Power supply, cutoff, mounting, cables and level compatibility are unverified. If a gap blocks a test, first evaluate an existing device or a reduced-scope offline test. Record the missing function, measured requirements, existing substitutes, dated CAD estimate and source before recommending a purchase.

Before flashing, identify the target explicitly, save recoverable firmware or document recovery, review the exact build and pin configuration, verify outputs disabled and obtain a deliberate deployment action. Log firmware hash and tool versions. A failed identity, timing or electrical check blocks that bench stage only.
