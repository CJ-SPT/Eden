"""Exercise the signed template adapter with isolated native entry points."""

import json
import marshal
from pathlib import Path
import sys
from types import ModuleType, SimpleNamespace


def module(name):
    if name in sys.modules:
        return sys.modules[name]
    result = ModuleType(name)
    result.__path__ = []
    sys.modules[name] = result
    parent, _, child = name.rpartition('.')
    if parent:
        setattr(module(parent), child, result)
    return result


class UserError(Exception):
    pass


planet = 'eve.client.script.ui.shared.planet.'
library = module(planet + 'colonyTemplateWindow')
edit_mode = module(planet + 'planetEditModeContainer')
saving = module(planet + 'templateSavingUtil')
module('eve.common.script.planet.planetUtil').CMDCTRSTRING = 'CmdCtr'
verification = module('eveplanet.client.templates.verification')
constants = module('eveplanet.client.templates.templateConst')
constants.TemplateDictKeys = SimpleNamespace(PinData='P', LinkData='L', RouteData='R')
constants.TemplatePinDataDictKeys = SimpleNamespace(PinTypeID='T')
constants.TemplateLinkDataDictKeys = type('LinkKeys', (), {
    'Source': 'S', 'Destination': 'D', 'Level': 'Lv', '__iter__': lambda self: iter(('S', 'D', 'Lv'))})()
constants.TemplateRouteDataDictKeys = SimpleNamespace(Path='P', ItemQuantity='Q')
library.planetConst = SimpleNamespace(TYPEIDS_COMMAND_CENTER={2524})


def _verify_template(value):
    assert isinstance(value['Diam'], float)


def VerifyTemplate(value):
    try:
        verification._VerifyTemplate(value)
    except RuntimeError as error:
        raise UserError('PITemplateVerificationFailed') from error


verification._VerifyTemplate = _verify_template
values = {'Cmt': 'Water "north" \\ cafe \N{LATIN SMALL LETTER E WITH ACUTE}',
          'Diam': 12000.0, 'Pln': 2016, 'CmdCtrLv': 4,
          'P': [{'T': 2544}, {'T': 2473}], 'L': [{'S': 1, 'D': 2, 'Lv': 1}],
          'R': [{'P': [1, 2], 'T': 2268, 'Q': 3000}]}
fixture_path = Path(sys.argv[2])
clipboard = []
library.blue = SimpleNamespace(clipboard=SimpleNamespace(SetClipboardData=clipboard.append))
library.message_player = lambda *args, **kwargs: None
library.GetByLabel = lambda name: name


def native_save(raw, filename=None, encoding=None):
    data = json.loads(raw)
    VerifyTemplate(data)
    path = Path(filename) if filename else fixture_path
    if encoding:
        path.write_text(raw, encoding=encoding)
    else:
        path.write_bytes(raw)
    return True


saving.SaveToLocalFile = native_save
edit_mode.SaveToLocalFile = native_save
library.SaveToLocalFile = native_save


class NativeJson(object):
    @staticmethod
    def dumps(obj, sort_keys=False):
        return json.dumps(obj, sort_keys=sort_keys).encode('ascii')


native_globals = dict(globals(), json=NativeJson)
exec('''def export(self, caption, ok):
    return json.dumps(obj=values, sort_keys=True).decode('unicode-escape')

def rename(self):
    renamed = dict(values, Cmt=values['Cmt'] + ' renamed')
    text = json.dumps(obj=renamed, sort_keys=True).decode('unicode-escape')
    return library.SaveToLocalFile(text, str(fixture_path), encoding='unicode-escape')
''', native_globals)
edit_mode.PlanetEditModeContainer = type('PlanetEditModeContainer', (), {'_GetJsonInfoToStore': native_globals['export']})
library.ColonyTemplateEntry = type('ColonyTemplateEntry', (), {'UpdateDescription': native_globals['rename']})
editor = edit_mode.PlanetEditModeContainer()
try:
    json.loads(editor._GetJsonInfoToStore('', ''))
    raise AssertionError('native unescaping should invalidate the comment')
except ValueError:
    pass

expression = marshal.loads(Path(sys.argv[1]).read_bytes())
assert eval(expression, {}) == {}
adapter = verification._VerifyTemplate
assert eval(expression, {}) == {}
assert verification._VerifyTemplate is adapter
serialized = editor._GetJsonInfoToStore('', '')
assert json.loads(serialized) == values
assert edit_mode.SaveToLocalFile(serialized, encoding='unicode-escape')
assert json.loads(fixture_path.read_bytes()) == values

entry = library.ColonyTemplateEntry()
entry.colonyTemplate = SimpleNamespace(loadedTemplate=values)
entry.CopyToClipboard()
assert json.loads(clipboard.pop()) == values
assert entry.UpdateDescription()
assert json.loads(fixture_path.read_bytes())['Cmt'] == values['Cmt'] + ' renamed'
# External text and previously encoded file content both remain usable.
assert library.SaveToLocalFile(json.dumps(values, ensure_ascii=False), encoding='unicode-escape')
assert json.loads(fixture_path.read_bytes()) == values
assert library.SaveToLocalFile(json.dumps(values, ensure_ascii=False).encode('utf-8'))
assert json.loads(fixture_path.read_bytes()) == values

VerifyTemplate(values)
VerifyTemplate(dict(values, P=[{'T': 2524}] + values['P'], L=values['L'] + [{'S': 'CmdCtr', 'D': 1, 'Lv': 0}]))
for invalid in (
    dict(values, L=None), dict(values, R=None), dict(values, L=[{'S': 1, 'D': 3, 'Lv': 0}]),
    dict(values, P=values['P'] + [{'T': 2524}]),
    dict(values, L=[{'S': 'CmdCtr', 'D': 2, 'Lv': 0}]), dict(values, L=[{'S': [], 'D': 2, 'Lv': 0}]),
    dict(values, L=[{'S': 1, 'D': 2, 'Lv': 11}]), dict(values, L=values['L'] + [{'S': 2, 'D': 1, 'Lv': 0}]),
    dict(values, R=[{'P': [1, 3], 'T': 2268, 'Q': 3000}]), dict(values, R=[{'P': [1, 2, 1], 'T': 2268, 'Q': 3000}]),
    dict(values, R=[{'P': [1, 2], 'T': 2268, 'Q': 0}]),
):
    try:
        VerifyTemplate(invalid)
        raise AssertionError('accepted malformed template: ' + repr(invalid))
    except UserError as error:
        assert str(error) == 'PITemplateVerificationFailed'

print('Colony template assertions passed')
