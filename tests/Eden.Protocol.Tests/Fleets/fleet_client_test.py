"""Replay the pinned fleet service and roster panel with inert UI objects."""
import importlib.util
import json
import os
from pathlib import Path
import tempfile
import unittest
import zipfile
import zlib


CLIENT = os.environ.get('EDEN_TEST_CLIENT_ROOT')
REPOSITORY = Path(__file__).resolve().parents[3]
FLEET = 'eve/client/script/ui/shared/fleet/fleet.pyj'
FLEET_SERVICE = 'eve/client/script/parklife/fleetSvc.pyj'
SCROLL = 'carbonui/control/scroll.pyj'


@unittest.skipUnless(CLIENT, 'Set EDEN_TEST_CLIENT_ROOT for pinned native fleet checks')
class FleetClientTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        spec = importlib.util.spec_from_file_location('eden_builder', REPOSITORY / 'tools/Build-SkillClient.py')
        builder = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(builder)
        cls.root = Path(CLIENT)
        cls.run_compiler = staticmethod(builder.run_compiler)
        cls.python2 = os.environ.get('EDEN_PYTHON2') or ('python2.7' if os.name != 'nt' else None)
        original = cls.root / '.eden-original-code.ccp'
        if not original.is_file():
            original = cls.root / 'tq/code.ccp'
        scratch = tempfile.TemporaryDirectory(prefix='eden-fleet-native-')
        cls.addClassCleanup(scratch.cleanup)
        cls.work = Path(scratch.name)
        overlay = cls.work / 'overlay.json'
        overlay.write_text(json.dumps({'datasets': {}, 'messages': {}, 'alpha': {}}), encoding='utf-8')
        package = cls.work / 'code.ccp'
        builder.build(cls.root, overlay, package)
        with zipfile.ZipFile(original) as stock, zipfile.ZipFile(package) as patched:
            for variant, archive in [('stock', stock), ('patched', patched)]:
                (cls.work / f'{variant}-panel.pyc').write_bytes(zlib.decompress(archive.read(FLEET)))
                (cls.work / f'{variant}-service.pyc').write_bytes(zlib.decompress(archive.read(FLEET_SERVICE)))
            (cls.work / 'scroll.pyc').write_bytes(zlib.decompress(stock.read(SCROLL)))
            cls.scroll_unchanged = stock.read(SCROLL) == patched.read(SCROLL)

    def test_join_notification_during_roster_rebuild_defers_nested_wing_refresh(self):
        self.assertTrue(self.scroll_unchanged)
        self.run_compiler(self.root, self.work, REPLAY_HELPERS + PANEL_REPLAY, self.python2)

    def test_self_join_initializes_the_restored_fleet_after_character_selection(self):
        self.run_compiler(self.root, self.work, REPLAY_HELPERS + RECONNECT_REPLAY, self.python2)


REPLAY_HELPERS = r'''
import marshal

def read_method(path, class_name, method, globals_, defaults=()):
    with open(path, 'rb') as stream:
        stream.read(8)
        module = marshal.load(stream)
    cls = next(code for code in module.co_consts if getattr(code, 'co_name', None) == class_name)
    code = next(code for code in cls.co_consts if getattr(code, 'co_name', None) == method)
    globals_['__builtins__'] = getattr(__builtins__, '__dict__', __builtins__)
    return type(read_method)(code, globals_, None, defaults)

class Node(dict):
    __getattr__ = dict.get
    Get = dict.get

    def __setattr__(self, field, value):
        self[field] = value
'''


PANEL_REPLAY = r'''
def replay(path, assert_first_pass):
    scheduled = []
    roster = {1: Node(charID=1), 2: Node(charID=2)}
    scroll = Node(destroyed=False)
    root = Node(id=('fleet', 'wing_11'), idx=0, scroll=scroll, openByDefault=True)
    scroll.nodes = [root]
    def reset_scroll(contentList):
        root.subNodes = []
        scroll.nodes = [root]
    scroll.Load = reset_scroll
    scroll.GetNodes = lambda: scroll.nodes
    scroll.RemoveNodes = lambda nodes: [scroll.nodes.remove(node) for node in nodes]
    panel = Node(destroyed=False, sr=Node(scroll=scroll), CheckHint=lambda: None)
    panel.HandleFleetChanged = lambda: scheduled.append('refresh')
    errors = []
    def load_fleet():
        try:
            scroll.PrepareSubContent(root)
        except Exception as error:
            errors.append(error)
            raise
    panel.LoadFleet = load_fleet
    root.GetSubContent = lambda node: [Node(squad=12, members=sorted(panel.members))]
    scroll.PrepareSubContent = read_method('scroll.pyc', 'Scroll', 'PrepareSubContent', {
        'uicore': Node(registry=Node(GetListGroupOpenState=lambda group, default: default)),
    }, (False, True)).__get__(scroll)
    changed = read_method(path, 'MyFleetPanel', 'DoHandleFleetChanged', {
        'FleetSvc': lambda: Node(GetMembers=lambda: roster),
        'session': Node(charid=2),
        'blue': Node(pyos=Node(synchro=Node(SleepWallclock=lambda ms: None))),
    }).__get__(panel)
    reload_entry = read_method(path, 'MyFleetPanel', 'ReloadScrollEntry', {}).__get__(panel)
    panel.AddChar = lambda member: reload_entry(root)
    joined = read_method(path, 'MyFleetPanel', 'OnFleetJoin_Local', {
        'session': Node(charid=2),
    }).__get__(panel)

    def add_nodes(index, nodes, parent, **options):
        # Model a fleetmate joining after the scroll has inserted the wing's
        # children but before PrepareSubContent assigns the parent's subNodes.
        scroll.nodes[index:index] = nodes
        if 3 not in roster:
            roster[3] = Node(charID=3)
            joined(roster[3])

    scroll.AddNodes = add_nodes
    changed()
    assert not errors, errors
    members = [node.members for node in scroll.nodes[1:]]
    assert_first_pass(members, scheduled)
    if scheduled:
        scheduled.pop()
        changed()
        assert not errors, errors
    return [node.members for node in scroll.nodes[1:]], reload_entry, root

def stock_first_pass(members, scheduled):
    assert members == [[1, 2], [1, 2]] and scheduled == [], (members, scheduled)

def patched_first_pass(members, scheduled):
    assert members == [[1, 2]] and scheduled == ['refresh'], (members, scheduled)

replay('stock-panel.pyc', stock_first_pass)
members, reload_entry, root = replay('patched-panel.pyc', patched_first_pass)
assert members == [[1, 2, 3]], members
# Once the rebuild has finished, a normal incremental refresh still runs.
reload_entry(root)
assert [node.members for node in root.scroll.nodes[1:]] == [[1, 2, 3]]
'''


RECONNECT_REPLAY = r'''
def replay_reconnect(path, restores_roster):
    fleet_id = 100
    member = Node(charID=2)
    state = Node(fleetID=fleet_id, members={1: Node(charID=1), 2: member, 3: Node(charID=3)},
                 wings={11: Node(squads={12: Node()})}, options=Node(isFreeMove=True), motd='Rally')
    bound_ids = []
    reads = []
    events = []
    primed = []
    session = Node(charid=member.charID, fleetid=None)
    service = Node(fleet=None, members={}, wings={}, options=Node(isFreeMove=False), motd=None)

    def read_state():
        reads.append(fleet_id)
        return state

    moniker = Node(GetInitState=read_state)

    def get_fleet(requested_id):
        bound_ids.append(requested_id)
        return moniker

    globals_ = {
        'session': session,
        'GetFleet': get_fleet,
        'cfg': Node(eveowners=Node(Prime=lambda ids: primed.append(sorted(ids)))),
        'sm': Node(ScatterEvent=lambda *args: events.append(args[0]),
                   GetService=lambda name: Node(InvalidateFlags=lambda: None)),
        'uthread2': Node(StartTasklet=lambda task: None),
    }
    service.InitFleet = read_method(path, 'FleetSvc', 'InitFleet', globals_).__get__(service)
    joined = read_method(path, 'FleetSvc', 'OnFleetJoin', globals_).__get__(service)

    service.InitFleet()
    assert bound_ids == [] and reads == [], (bound_ids, reads)
    session.fleetid = fleet_id
    joined(member)
    if not restores_roster:
        assert service.fleet is None and service.members == {} and bound_ids == [] and reads == []
        return

    assert bound_ids == [fleet_id] and reads == [fleet_id], (bound_ids, reads)
    assert service.fleet is moniker and service.fleetID == fleet_id
    assert service.members == state.members and service.wings == state.wings
    assert service.options == state.options and service.motd == state.motd
    assert primed == [[1, 2, 3]] and 'OnMyFleetInited' in events, (primed, events)
    # A later refresh uses the same moniker instead of allocating another one.
    service.InitFleet()
    assert bound_ids == [fleet_id] and reads == [fleet_id, fleet_id], (bound_ids, reads)


replay_reconnect('stock-service.pyc', False)
replay_reconnect('patched-service.pyc', True)
'''


if __name__ == '__main__':
    unittest.main()
