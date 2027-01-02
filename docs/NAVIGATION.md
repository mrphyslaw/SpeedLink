# Navigation and shared connection

SpeedLink has four sections across the top. All share the adapter list and
**Connect / Disconnect**. Choose a COM port for vLinker FS or OBDLink EX.
SpeedLink manages the USB baud for both serial adapters. Select Openport, Mongoose
or another compatible J2534 device directly by name.

SpeedLink remembers the last valid selection. If a J2534 driver disappears,
use **Set up adapter** to choose a device or restore the driver and select
**Refresh devices**. See [adapter requirements](ADAPTERS.md).

| Section | Views and actions |
| --- | --- |
| **ECU** | **Diagnostics**, **Read backup**, and **Saved backups** |
| **Editor** | Maps, named layouts, and **ROM information…** beside Save copy |
| **Logging** | **Live** and **Recordings** |
| **Flash & Recovery** | Gen 1 writing, recovery and saved-write verification, plus **Gen 2 flashing & recovery…** |

![Editor with four top sections and shared adapter controls](images/navigation-editor.png)

Switching sections preserves the open ROM, unsaved edits, map layouts, recording
viewer and ordinary adapter connection. Each section remembers its last view
while the app is open. Editing and reviewing recordings work without an adapter.
The editor's **ROM information…** inspects the document's most recently saved
file. Its heading identifies this as saved-file inspection; unsaved edits remain
in Maps. Choose **Maps** to return to the same editing workspace.

## Work with the connected ECU

Open **ECU → Diagnostics** to read engine fault codes, readiness and available
freeze frame. **Connect & read codes** uses the shared adapter selection and stays
on Diagnostics. No ROM is required. See the [diagnostics guide](DIAGNOSTICS.md).

Use **ECU → Read backup** for two matching ROM reads and retained verification
records. Known ROMs select their read protocol automatically; choose the generation
there for an unknown ROM. **Saved backups** lists reads by date, calibration and
status. Select a row to open its folder or open a verified backup in the Editor.
See [reading a ROM](DUMP_A_ROM.md).

## Keep an operation visible

Reading, logging and diagnostic operations keep a status strip and **Stop** action
visible when you switch sections. The bottom progress indicator stays visible.
Only one adapter operation may run at a time. Stop logging before diagnostics or
programming. After a ROM read, use **Reconnect & read codes** in Diagnostics or
**Reconnect to log** in Live. On Read backup, **Reconnect for backup** gets the
reader ready after a previous backup or logging session. Select **Read & verify
backup** or **Start logging** separately when ready.

Opening **Flash & Recovery** preserves an idle ordinary connection. Before a
flash-related ECU-state check, identification or write, SpeedLink closes that
ordinary session and opens the existing exclusive programming transport for the
same selected adapter. An active read, log or diagnostic operation blocks this
handoff. There is no need to visit another page or manually close an idle session.

While programming uses the adapter, selection, Connect/Disconnect and section
navigation are locked. The flashing workflow retains its own stage-dependent Stop
rules and confirmation prompts. When its transport closes, the shared controls
show Disconnected; reconnect there for normal ECU communication. For Gen 2 L3ECEA000/L3CGEE000, choose **Gen 2 flashing & recovery…** in this
section. It opens the dedicated Gen 2 window after releasing an idle shared
connection. See the [Gen 1](FLASHING.md) and [Gen 2](GEN2_FLASHING.md) guides.

## Existing shortcuts and settings

Existing navigation shortcuts still open the corresponding grouped view:

| Default | Destination |
| --- | --- |
| Ctrl+1 | ECU → Read backup |
| Ctrl+2 | Editor → Maps |
| Ctrl+3 | Logging → Live |
| Ctrl+4 | Logging → Recordings |
| Ctrl+5 | Editor → ROM information |
| Ctrl+6 | ECU → Saved backups |
| Ctrl+7 | Flash & Recovery |
| Ctrl+8 | ECU → Diagnostics |

Customize bindings under **Tools → Keyboard shortcuts…**. Ctrl+B hides or
restores the map browser. Use **View → Map cell colors** to switch between
green-low and red-low shading. Your workspace tabs and pinned maps stay in place.

![Shared adapter settings available from every section](images/shared-connection.png)

The screenshots use synthetic examples and do not show a live ECU operation.
