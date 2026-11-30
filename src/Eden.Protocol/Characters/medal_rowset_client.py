"""Build 3662168: allow the native medal reader to omit FilterRowset.get's default."""
from eve.common.script.sys import rowset


if not getattr(rowset.FilterRowset.get, '_eden_optional_default', False):
    _filter_rowset_get = rowset.FilterRowset.get

    def get_filter_rowset_item(self, key, default=None):
        return _filter_rowset_get(self, key, default)

    get_filter_rowset_item._eden_optional_default = True
    rowset.FilterRowset.get = get_filter_rowset_item
