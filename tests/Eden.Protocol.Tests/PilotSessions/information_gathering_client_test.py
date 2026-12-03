"""Run Eden's signed adapter with a pinned-shape local Carbon transport fixture."""
import builtins
import marshal
import sys
from types import ModuleType, SimpleNamespace


class LaunchError(Exception):
    pass


class SettingsSvc:
    def UpdateSettingsStatistics(self):
        settings_calls.append("update")
        if stock_error:
            raise LaunchError("native settings error")
        return "native result"

    def OnSessionReset(self):
        settings_calls.append("reset")
        return "native reset"


class Gathering:
    def __init__(self):
        self.isEnabled = True
        self.serverEvents = {event_id}
        self.rows = {}

    def LogInfoEvent(self, kind, itemID=None, itemID2=None, int_1=None, int_2=None, int_3=None,
                     char_1=None, char_2=None, char_3=None, float_1=None, float_2=None, float_3=None):
        assert kind in self.serverEvents
        self.serverEvents.remove(kind)
        self.rows[kind] = [[filetime, itemID, itemID2, int_1, int_2, int_3,
                            char_1, char_2, char_3, float_1, float_2, float_3]]

    def SendInfo(self):
        sent.append(self.rows)
        self.rows = {}


def start_service(name):
    assert name == "infoGatheringSvc"
    service_calls.append(name)
    return gathering


def enqueue(callback, *args):
    pending.append((callback, args))


def install(blob):
    expression = marshal.loads(bytes.fromhex(blob)).decode("ascii")
    assert eval(expression, {}) == {}


def drain():
    callback, args = pending.pop(0)
    callback(*args)


event_id = 2103662168
filetime = 134110080000000000
enabled, disabled = sys.argv[1:3]
session = SimpleNamespace(sid=5, charid=None)
stock_error = False
ticks = iter([])
pending, sent, service_calls, settings_calls = [], [], [], []
gathering = Gathering()
builtins.session = session
builtins.sm = SimpleNamespace(StartService=start_service)
sys.modules["blue"] = SimpleNamespace(os=SimpleNamespace(GetWallclockTime=lambda: next(ticks)))
sys.modules["uthread"] = SimpleNamespace(new=enqueue)
for module in ("carbonui", "carbonui.services", "carbonui.services.settingsSvc"):
    sys.modules[module] = ModuleType(module)
sys.modules["carbonui.services.settingsSvc"].SettingsSvc = SettingsSvc
stock_update, stock_reset = SettingsSvc.UpdateSettingsStatistics, SettingsSvc.OnSessionReset

install(disabled)
assert SettingsSvc.UpdateSettingsStatistics is stock_update
install(enabled)
settings = SettingsSvc()
assert settings.UpdateSettingsStatistics() == "native result"
assert pending == service_calls == []
session.charid = 90000001
for elapsed, bucket in ((99, 0), (100, 1), (499, 1), (500, 2), (1999, 2), (2000, 3)):
    gathering = Gathering()
    install(enabled)
    ticks = iter([filetime, filetime + 10000 * elapsed])
    calls_before = len(service_calls)
    assert settings.UpdateSettingsStatistics() == "native result"
    assert len(service_calls) == calls_before and len(pending) == 1
    assert SettingsSvc.UpdateSettingsStatistics is stock_update and SettingsSvc.OnSessionReset is stock_reset
    drain()
    assert sent.pop() == {event_id: [[filetime, None, None, bucket, None, None, None, None, None, None, None, None]]}
    assert len(service_calls) == calls_before + 1

install(enabled)
install(disabled)
assert SettingsSvc.UpdateSettingsStatistics is stock_update
install(enabled)
assert settings.OnSessionReset() == "native reset"
assert SettingsSvc.UpdateSettingsStatistics is stock_update and SettingsSvc.OnSessionReset is stock_reset
install(enabled)
ticks = iter([filetime, filetime + 10000])
assert settings.UpdateSettingsStatistics() == "native result"
calls_before = len(service_calls)
session.sid += 1
drain()
assert sent == [] and len(service_calls) == calls_before
install(enabled)
ticks = iter([filetime])
stock_error = True
try:
    settings.UpdateSettingsStatistics()
except LaunchError:
    pass
else:
    raise AssertionError("The adapter hid the native settings error")
assert SettingsSvc.UpdateSettingsStatistics is stock_update and pending == []
