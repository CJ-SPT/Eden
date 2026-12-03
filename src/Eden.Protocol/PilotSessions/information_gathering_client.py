"""One optional Eden timing category over the pinned Carbon Information Gathering service."""
import blue
import uthread
from carbonui.services.settingsSvc import SettingsSvc


def settings_method(bound):
    return getattr(bound, 'im_func', bound)


def clock_ticks():
    try:
        return blue.os.GetWallclockTime()
    except Exception:
        return None


def report_settings_latency(owner, bucket):
    try:
        if owner != (session.sid, session.charid):
            return
        gathering = sm.StartService('infoGatheringSvc')
        if (owner == (session.sid, session.charid) and gathering.isEnabled
                and eden_information_event in gathering.serverEvents):
            gathering.LogInfoEvent(eden_information_event, int_1=bucket)
            gathering.SendInfo()
    except Exception:
        # Diagnostics are optional, including if the native service cannot start after sign-in.
        return


def install_eden_information_diagnostics():
    update = settings_method(SettingsSvc.UpdateSettingsStatistics)
    previous_restore = getattr(update, '_eden_information_restore', None)
    if previous_restore is not None:
        previous_restore()
    if not eden_information_enrolled:
        return

    native_update = settings_method(SettingsSvc.UpdateSettingsStatistics)
    native_reset = settings_method(SettingsSvc.OnSessionReset)

    def restore():
        if settings_method(SettingsSvc.UpdateSettingsStatistics) is measure:
            SettingsSvc.UpdateSettingsStatistics = native_update
        if settings_method(SettingsSvc.OnSessionReset) is reset:
            SettingsSvc.OnSessionReset = native_reset

    def measure(self):
        if not session.charid:
            return native_update(self)
        restore()
        owner = (session.sid, session.charid)
        start = clock_ticks()
        result = native_update(self)
        end = clock_ticks()
        if start is not None and end is not None and end >= start:
            milliseconds = (end - start) // 10000
            bucket = int(milliseconds >= 100) + int(milliseconds >= 500) + int(milliseconds >= 2000)
            try:
                uthread.new(report_settings_latency, owner, bucket)
            except Exception:
                pass
        return result

    def reset(self):
        restore()
        return native_reset(self)

    measure._eden_information_restore = restore
    SettingsSvc.UpdateSettingsStatistics = measure
    SettingsSvc.OnSessionReset = reset


install_eden_information_diagnostics()
