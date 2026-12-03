"""Compare the signed Python 2.7 function with its HUD-only reference source."""
import io
import struct
import sys
from types import SimpleNamespace


def reference(settings):
    return {
        "showModuleTooltips": bool(settings.user.ui.Get("showModuleTooltips", True)),
        "showEmptySlots": bool(settings.user.ui.Get("showEmptySlots", False)),
    }


def decode(data):
    stream = io.BytesIO(data)

    def size():
        return struct.unpack("<i", stream.read(4))[0]

    def entry():
        token = stream.read(1)
        if token in (b"s", b"t"):
            return stream.read(size())
        if token == b"(":
            return tuple(entry() for _ in range(size()))
        return {b"N": None, b"T": True, b"F": False}[token]

    assert stream.read(1) == b"c"
    assert size() == size() == 0
    stack_limit = size()
    assert size() == 0x43
    code, constants, names = entry(), entry(), entry()
    assert entry() == entry() == entry() == ()
    assert isinstance(entry(), bytes)
    assert isinstance(entry(), bytes)
    assert size() == 1
    assert entry() == b""
    assert stream.read() == b""
    return code, constants, names, stack_limit


def evaluate(data, settings):
    code, constants, names, stack_limit = decode(data)
    stack = []
    cursor = 0
    allowed_globals = {b"bool": bool, b"settings": settings}
    while cursor < len(code):
        opcode = code[cursor]
        cursor += 1
        if opcode >= 90:
            operand = struct.unpack_from("<H", code, cursor)[0]
            cursor += 2
        if opcode == 105:  # BUILD_MAP
            stack.append({})
        elif opcode == 116:  # LOAD_GLOBAL
            stack.append(allowed_globals[names[operand]])
        elif opcode == 106:  # LOAD_ATTR
            assert names[operand] in (b"user", b"ui", b"Get")
            stack.append(getattr(stack.pop(), names[operand].decode("ascii")))
        elif opcode == 100:  # LOAD_CONST
            value = constants[operand]
            stack.append(value.decode("ascii") if isinstance(value, bytes) else value)
        elif opcode == 131:  # CALL_FUNCTION with positional arguments
            arguments = stack[-operand:]
            del stack[-operand:]
            function = stack.pop()
            assert function in (bool, settings.user.ui.Get)
            stack.append(function(*arguments))
        elif opcode == 54:  # STORE_MAP in Python 2.7 orders the stack as map, value, key.
            key, value = stack.pop(), stack.pop()
            stack[-1][key] = value
        elif opcode == 83:  # RETURN_VALUE
            assert cursor == len(code) and len(stack) == 1
            return stack.pop()
        else:
            raise AssertionError(f"Unexpected Python 2.7 opcode {opcode}")
        assert len(stack) <= stack_limit
    raise AssertionError("The producer did not return")


enabled, disabled = map(bytes.fromhex, sys.argv[1:])
for values in ({}, {"showEmptySlots": 1}, {"showModuleTooltips": 0, "showEmptySlots": True, "unrelated": "ignored"}):
    settings = SimpleNamespace(user=SimpleNamespace(ui=SimpleNamespace(Get=values.get)))
    assert evaluate(enabled, settings) == reference(settings)
    assert evaluate(disabled, settings) == {}
