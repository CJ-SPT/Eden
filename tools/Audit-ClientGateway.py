"""Inventory public-gateway protobuf request types in the pinned client without importing it."""

import argparse
from collections import Counter, defaultdict
import csv
import hashlib
from pathlib import Path
import re
import runpy
import sys
import zipfile
import zlib


GENERATED_PUBLIC = "eveProto/generated/eve_public/"
REQUEST_NAME = re.compile(r"(?:[A-Za-z_][A-Za-z0-9_]*)?Request\Z")
ENVELOPE_TYPES = {"eve_public.Request", "eve_public.internal_gateway.Request"}
STORE = {"STORE_NAME", "STORE_FAST", "STORE_GLOBAL", "STORE_DEREF"}
LOAD = {"LOAD_NAME", "LOAD_FAST", "LOAD_GLOBAL", "LOAD_DEREF"}


def varint(raw, index):
    result = 0
    for shift in range(0, 70, 7):
        value = raw[index]
        index += 1
        result |= (value & 127) << shift
        if value < 128:
            return result, index
    raise ValueError("Invalid protobuf varint")


def descriptor_fields(raw):
    """Read length-delimited fields from inert protobuf descriptors."""
    index = 0
    while index < len(raw):
        tag, index = varint(raw, index)
        kind = tag & 7
        if kind == 2:
            length, index = varint(raw, index)
            end = index + length
            if end > len(raw):
                raise ValueError("Truncated protobuf field")
            yield tag >> 3, raw[index:end]
            index = end
        elif kind == 0:
            _, index = varint(raw, index)
        elif kind == 1:
            index += 8
        elif kind == 5:
            index += 4
        else:
            raise ValueError(f"Unsupported protobuf descriptor wire type {kind}")


def descriptor_request_types(code):
    constants = code.co_consts
    raw = constants[constants.index("serialized_pb") + 1]
    # xdis returns Python 2 byte strings as Latin-1 Unicode.
    fields = list(descriptor_fields(raw.encode("latin-1") if isinstance(raw, str) else raw))
    package = next(value.decode("ascii") for number, value in fields if number == 2)
    if package != "eve_public" and not package.startswith("eve_public."):
        raise ValueError(f"Unexpected public protobuf package {package}")

    def names(message, parent=""):
        fields = list(descriptor_fields(message))
        literal = next(value.decode("ascii") for number, value in fields if number == 1)
        name = f"{parent}{literal}"
        full_name = f"{package}.{name}"
        if REQUEST_NAME.fullmatch(literal) and full_name not in ENVELOPE_TYPES:
            yield name, full_name
        for number, value in fields:
            if number == 3:
                yield from names(value, f"{name}.")

    return dict(route for number, message in fields if number == 4 for route in names(message))


def binary_safe_unmarshaller(base):
    class BinarySafeUnmarshaller(base):
        def t_string(self, save_ref, bytes_for_s):
            raw = self.fp.read(self.read_uint32())
            # The default xdis decoder drops bytes that are invalid UTF-8.
            return self.r_ref(raw if bytes_for_s else raw.decode("latin-1"), save_ref)

    return BinarySafeUnmarshaller


def references(module, codes, proto_modules):
    """Find static class references through normal from-import and module aliases."""
    aliases = defaultdict(set)
    module_aliases = defaultdict(set)
    for _, instructions in codes:
        current = ""
        member = None
        for instruction in instructions:
            name = instruction.argval
            if instruction.opname == "IMPORT_NAME":
                current, member = name, None
            elif instruction.opname == "IMPORT_FROM":
                member = name
            elif instruction.opname in STORE:
                if member in proto_modules.get(current, {}):
                    aliases[name].add(proto_modules[current][member])
                source = current if member is None else f"{current}.{member}"
                if source in proto_modules:
                    module_aliases[name].add(source)
                if member is None:
                    current = ""
            elif instruction.opname not in {"LOAD_ATTR"}:
                current, member = "", None

    for path, instructions in codes:
        for index, instruction in enumerate(instructions):
            if instruction.opname not in LOAD:
                continue
            name = instruction.argval
            types = set(aliases.get(name, ()))
            for imported in module_aliases.get(name, ()):
                members = []
                for follow in instructions[index + 1:]:
                    if follow.opname != "LOAD_ATTR":
                        break
                    members.append(follow.argval)
                    resolved = proto_modules[imported].get(".".join(members))
                    if resolved:
                        types.add(resolved)
            if len(types) == 1:
                yield next(iter(types)), (module, path, instruction.offset)


def server_types(root):
    """Read exact request literals and constant-prefix branches in Gateway adapters."""
    paths = list((root / "src/Eden.Protocol/Gateway").glob("*.cs"))
    texts = {path: path.read_text(encoding="utf-8-sig") for path in paths}
    constants = defaultdict(dict)
    for path, text in texts.items():
        scope = path.stem.split(".")[0]  # partial adapters share their constants
        for name, expression in re.findall(r"const string (\w+)\s*=\s*([^;]+);", text):
            constants[scope][name] = expression

    def resolve(expression, scope):
        parts = []
        for item in expression.split("+"):
            item = item.strip()
            parts.append(item[1:-1] if item.startswith('"') else resolve(constants[scope][item], scope))
        return "".join(parts)

    result = defaultdict(set)
    for path, text in texts.items():
        scope = path.stem.split(".")[0]
        relative = path.relative_to(root).as_posix()
        text = re.sub(r"//[^\n]*|/\*.*?\*/", "", text, flags=re.S)
        for request in re.findall(r'"(eve_public\.[A-Za-z0-9_.]+Request)"', text):
            result[request].add(relative)
        for prefix, request in re.findall(r'\b(\w+)\s*\+\s*"([A-Za-z0-9_]+Request)"', text):
            full_name = resolve(constants[scope][prefix], scope) + request
            if full_name.startswith("eve_public."):
                result[full_name].add(relative)
    return result


def write_output(output, registered, sites, owners):
    output.mkdir(parents=True, exist_ok=True)
    with (output / "gateway-requests.csv").open("w", newline="", encoding="utf-8") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(["request_type", "status", "schema_module", "client_references", "first_client_reference", "server_source"])
        for name in sorted(registered.keys() | owners.keys()):
            references_ = sorted(sites[name])
            first = f"{references_[0][0]}:{references_[0][1]}@{references_[0][2]}" if references_ else ""
            status = classify(name, registered, owners)
            writer.writerow([name, status, registered.get(name, ""), len(references_), first, "; ".join(sorted(owners.get(name, ())))])


def classify(name, registered, owners):
    if name not in registered:
        return "server-only"
    return "handler-candidate" if name in owners else "no-handler-found"

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--archive", required=True, type=Path)
    parser.add_argument("--output", type=Path, default=Path("artifacts/client-route-inventory"))
    parser.add_argument("--registry-output", type=Path, help="Write all pinned request type names in ordinal order")
    parser.add_argument("--python-libs", type=Path)
    args = parser.parse_args()
    if args.python_libs:
        sys.path.insert(0, str(args.python_libs.resolve()))
    from xdis.bytecode import Bytecode
    from xdis.opcodes.opcode_2x import opcode_27
    from xdis.unmarshal import VersionIndependentUnmarshaller

    companion = runpy.run_path(str(Path(__file__).with_name("Audit-ClientRoutes.py")))
    if hashlib.sha256(args.archive.read_bytes()).hexdigest() != companion["PINNED_SHA256"]:
        parser.error("Archive does not match pinned build 3662168. Supply the original code.ccp archive.")

    proto_modules = {}
    registered = {}
    sites = defaultdict(set)
    decode = companion["pinned_decoder"](VersionIndependentUnmarshaller)
    decode_proto = companion["pinned_decoder"](binary_safe_unmarshaller(VersionIndependentUnmarshaller))
    with zipfile.ZipFile(args.archive) as archive:
        def read(name):
            return decode(zlib.decompress(archive.read(name)))

        modules = sorted({name for name in archive.namelist() if name.endswith(".pyj")})
        for name in modules:
            if not name.startswith(GENERATED_PUBLIC) or not name.endswith("_pb2.pyj"):
                continue
            requests = descriptor_request_types(decode_proto(zlib.decompress(archive.read(name))))
            proto_modules[name.removesuffix(".pyj").replace("/", ".")] = requests
            for full_name in requests.values():
                if full_name in registered:
                    raise ValueError(f"Multiple schema declarations for {full_name}")
                registered[full_name] = name

        for name in modules:
            if name.endswith("_pb2.pyj"):
                continue
            code = list(companion["walk"](read(name)))
            if not any(any(symbol.startswith("eveProto.generated.eve_public") for symbol in item.co_names) for _, item in code):
                continue
            instructions = [(path, list(Bytecode(item, opcode_27))) for path, item in code]
            for full_name, site in references(name, instructions, proto_modules):
                sites[full_name].add(site)

    owners = server_types(Path(__file__).resolve().parents[1])
    write_output(args.output, registered, sites, owners)
    if args.registry_output:
        args.registry_output.write_text("\n".join(sorted(registered)) + "\n", encoding="utf-8")
    counts = Counter((classify(name, registered, owners), bool(sites[name])) for name in registered)
    print(f"Build 3662168: {len(modules):,} archive modules, {len(proto_modules):,} public schema modules")
    for (status, referenced), count in sorted(counts.items()):
        print(f"{status}, {'static class reference' if referenced else 'schema only'}: {count:,}")
    if unmatched := sorted(owners.keys() - registered.keys()):
        print("Server-only request types:", ", ".join(unmatched))


if __name__ == "__main__":
    main()
