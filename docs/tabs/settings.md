# Settings

The **Settings** tab contains global configuration options for OSRO Tools. Use the sidebar menu to navigate between categories.

## 1. Per-Profile Settings
These options are tied to your currently active profile.

* **Pause In Town:** Automatically pauses all macros and autopot functions when your character enters a town map.
* **Sounds On:** Toggles notification sounds for the profile.

## 2. Interface Settings
* **Language:** Change the display language.
* **App Theme:** Choose a Light, Dark, **System**, or **Custom** theme. With **Custom**, pick any accent color and choose **Light** or **Dark** mode.
* **Rows Configuration:** Adjust the number of visible rows in the **Songs**, **Macro Switch**, and **ATK x DEF** tabs.
* **Default Toggle Key:** Sets the default hotkey that will be automatically assigned to start and stop OSRO Tools whenever you create a brand new profile. (To change the hotkey for your *current* profile, edit the key box directly on the main top panel).

## 3. System Tray Settings
* **Disable Systray:** Hides the system tray icon entirely.
* **Minimize to Systray:** Hides the window in the system tray when minimized.
* **Close to Systray:** Hides the window in the system tray when closed. You must right-click the tray icon to fully exit.

## 4. Behavior & Advanced Settings
* **Pause When Chatting:** Pauses all macros when your game chat box is active. This stops you from accidentally typing macro keys into chat.
* **Pause When Dead:** Halts all activity if your character dies.
* **Show Exp Per Hour:** Adds a live experience tracker below your character name on the main panel.
* **Keep Dead Client Info:** Prevents the UI from clearing character data if the game client disconnects.
* **Multi-Key Hold Mode:** Controls what happens when you hold more than one key at the same time in [Skill Spammer](skill-spammer.md) or [ATK x DEF](atk-def.md):
  * **Round Robin (All Keys):** Alternates between all held keys.
  * **Last Pressed (Priority):** Spams only the newest key you pressed, and falls back to earlier held keys when you let go.
* **Autopot Priority:** Controls which row is used first when multiple [Autopot](autopot.md) rows trigger at the same time:
  * **Lowest Threshold First (Emergency):** Uses the lowest triggered `%` row first (such as an emergency heal at 30%).
  * **Slot Order (Classic):** Rotates from top to bottom across all triggered rows.
* **Town / Safe Maps:** Add or remove map names where **Pause In Town** stops automation. Click **+ Current** to add the map your character is standing on, or **Reset to Default** to restore the standard town list.
* **Debug View Controls:** Under developer settings, you can adjust **Debug View Height**, **Debug View Font Size**, or click **Reset to Default**.

## 5. Updates Settings
* **Check for updates on startup:** Automatically checks GitHub for a newer version when OSRO Tools opens.
* **Include beta releases:** Opt in to receive pre-release beta builds in addition to stable releases.
* **Check for Updates:** Manually checks GitHub right away. If a newer version is found, the update window displays the release notes, lets you click **Skip this version** for startup alerts, or click **Update & Restart** (which verifies the download's SHA-256 checksum before installing).

## 6. Tips
* If you want to check your active buffs for troubleshooting, open the **Status Logger** tab to see raw status data.

![Screenshot of the Settings tab showing the sidebar menu and interface options](../images/settings-interface.png)
