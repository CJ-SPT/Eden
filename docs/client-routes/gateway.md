# Pinned client public-gateway request inventory

Build **3662168**, `code.ccp` SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

The archive contains **12,789** Python modules, including **408** generated `eve_public` protobuf schema modules. The scan decoded the
embedded `FileDescriptorProto` values as bytes and extracted exact, fully qualified names of messages ending in `Request`. The public and
internal gateway request envelopes are excluded because they carry the payload whose type selects the route. The client bytecode scan
looks for static references to those message classes through protobuf imports and aliases. Schema-only names have no such reference in
the scan. Static references may include mock, developer or feature-gated code. They establish use of a class in the bytecode, while
runtime reachability and argument acceptance remain unverified. [Gateway inventory CSV](gateway-requests.csv)

| Eden source classification | Static class references | Schema only | Total |
| --- | ---: | ---: | ---: |
| Handler candidate | 55 | 2 | 57 |
| No handler found | 179 | 59 | 238 |
| Total client payload types | 234 | 61 | 295 |

The source comparison matches complete request type literals and constant-prefix dispatch branches under `Eden.Protocol/Gateway`.
The CSV records the schema module, reference count, first module/function/bytecode offset, and any matching Eden source. It also
records one server-only compatibility type, `eve_public.achievement.api.GetUnclaimedRewardsRequest`. The pinned reward read
and account license read now have adapters. [Pinned gateway reads](../protocol/characters.md#pinned-achievement-rewards-and-account-license-gateway-reads)

The client sends the typed request to the native gateway broker in `publicGateway/grpc/requestBroker.pyj`, `_send_request`.
Eden's public gateway still returns the existing payload-free status 501 envelope for unimplemented types. The server loads the
pinned name list and, with `EDEN_VERBOSE_LOGGING=1`, adds `known client request unimplemented` to the debug line for a matching 501.
The scan covers packaged public protobuf schemas and static class references in the Python client. Native-only request construction,
dynamic imports, XMPP, and external HTTP APIs require separate evidence. [CCP ESI overview](https://developers.eveonline.com/docs/services/esi/overview/)

Refresh the CSV and embedded lookup together from the repository root with xdis 6.3.0 available:

```powershell
python tools/Audit-ClientGateway.py `
  --archive 'E:\EdenDev\downpatch-3662168\tq\code.ccp' `
  --python-libs artifacts/python-libs `
  --output docs/client-routes `
  --registry-output src/Eden.Protocol/Gateway/client-gateway-requests.txt
```
