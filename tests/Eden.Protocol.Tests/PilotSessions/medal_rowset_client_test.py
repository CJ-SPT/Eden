"""Exercise the signed medal rowset adapter without importing game modules."""
import marshal
from pathlib import Path
import sys
import types


names = [
    'eve',
    'eve.common',
    'eve.common.script',
    'eve.common.script.sys',
    'eve.common.script.sys.rowset',
]
for name in names:
    module = types.ModuleType(name)
    if name != names[-1]:
        module.__path__ = []
    sys.modules[name] = module
    parent, _, child = name.rpartition('.')
    if parent:
        setattr(sys.modules[parent], child, module)


class FilterRowset(object):
    def __init__(self, items):
        self.items = items

    def get(self, key, default):
        return self.items.get(key, default)


sys.modules[names[-1]].FilterRowset = FilterRowset
expression = Path(sys.argv[1]).read_bytes()
eval(marshal.loads(expression), {})
details = FilterRowset({1: 'medal detail'})
assert details.get(1) == 'medal detail'
assert details.get(2) is None
assert details.get(2, 'missing') == 'missing'
installed = FilterRowset.get
eval(marshal.loads(expression), {})
assert FilterRowset.get is installed
print('Medal rowset assertions passed')
