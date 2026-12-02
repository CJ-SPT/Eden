"""Keep build 3662168's native colony template JSON and network references valid."""


def install_colony_template_compatibility():
    import json
    from eve.client.script.ui.shared.planet import colonyTemplateWindow, planetEditModeContainer, templateSavingUtil
    from eve.common.script.planet.planetUtil import CMDCTRSTRING
    from eveplanet.client.templates import verification
    from eveplanet.client.templates.templateConst import TemplateDictKeys, TemplatePinDataDictKeys
    from eveplanet.client.templates.templateConst import TemplateLinkDataDictKeys, TemplateRouteDataDictKeys

    if getattr(verification, '_eden_colony_templates', False):
        return

    def serialize(value):
        return json.dumps(value, ensure_ascii=True, separators=(',', ':'), sort_keys=True)

    class TemplateJsonText(str):
        def decode(self, encoding):
            # The two native writers immediately decode their JSON with unicode-escape.
            # Decode only the ASCII bytes, keeping JSON's own escapes for the next parser.
            return self.encode('ascii').decode('ascii')

    class TemplateJson(object):
        @staticmethod
        def dumps(obj, sort_keys=False):
            return TemplateJsonText(serialize(obj))

    def replace_json(owner, name):
        original = getattr(owner, name)
        original = getattr(original, 'im_func', original)
        namespace = dict(original.__globals__, json=TemplateJson)
        setattr(owner, name, type(original)(original.__code__, namespace, original.__name__, original.__defaults__))

    native_save = templateSavingUtil.SaveToLocalFile

    def save(newJSON, filename=None, encoding=None):
        # Clipboard input is Unicode and chat link input is UTF-8 bytes. Both can be
        # opened directly by the client's JSON loader, including previously saved files.
        return native_save(newJSON, filename, 'utf-8' if isinstance(newJSON, type(u'')) else None)

    original_verify = verification._VerifyTemplate

    def verify(template):
        original_verify(template)
        pins = template[TemplateDictKeys.PinData]
        command_types = colonyTemplateWindow.planetConst.TYPEIDS_COMMAND_CENTER
        centers = sum(pin[TemplatePinDataDictKeys.PinTypeID] in command_types for pin in pins)
        links = template.get(TemplateDictKeys.LinkData)
        routes = template.get(TemplateDictKeys.RouteData)
        if (centers > 1 or (centers and pins[0][TemplatePinDataDictKeys.PinTypeID] not in command_types)
                or not isinstance(links, list) or not isinstance(routes, list)):
            raise RuntimeError('Invalid template network')
        endpoints = set(range(1, len(pins) - centers + 1))
        if centers:
            endpoints.add(CMDCTRSTRING)
        edges = set()
        for link in links:
            if not isinstance(link, dict) or set(link) != set(TemplateLinkDataDictKeys):
                raise RuntimeError('Invalid template link')
            source = link[TemplateLinkDataDictKeys.Source]
            destination = link[TemplateLinkDataDictKeys.Destination]
            level = link[TemplateLinkDataDictKeys.Level]
            if (type(source) not in (int, str, type(u'')) or type(destination) not in (int, str, type(u''))
                    or source not in endpoints or destination not in endpoints or source == destination
                    or type(level) is not int or not 0 <= level <= eden_planetary_link_maximum):
                raise RuntimeError('Invalid template link')
            edge = frozenset((source, destination))
            if edge in edges:
                raise RuntimeError('Duplicate template link')
            edges.add(edge)
        for route in routes:
            path = route[TemplateRouteDataDictKeys.Path]
            quantity = route[TemplateRouteDataDictKeys.ItemQuantity]
            if (not 2 <= len(path) <= eden_planetary_path_maximum or len(set(path)) != len(path)
                    or type(quantity) is not int or quantity <= 0
                    or any(type(node) is not int for node in path)
                    or any(frozenset(pair) not in edges for pair in zip(path, path[1:]))):
                raise RuntimeError('Invalid template route')

    def copy_to_clipboard(self, *args):
        text = serialize(self.colonyTemplate.loadedTemplate).encode('ascii').decode('ascii')
        colonyTemplateWindow.blue.clipboard.SetClipboardData(text)
        colonyTemplateWindow.message_player(colonyTemplateWindow.GetByLabel('UI/PI/Copied'), flash_existing=False)

    templateSavingUtil.SaveToLocalFile = save
    planetEditModeContainer.SaveToLocalFile = save
    colonyTemplateWindow.SaveToLocalFile = save
    replace_json(planetEditModeContainer.PlanetEditModeContainer, '_GetJsonInfoToStore')
    replace_json(colonyTemplateWindow.ColonyTemplateEntry, 'UpdateDescription')
    colonyTemplateWindow.ColonyTemplateEntry.CopyToClipboard = copy_to_clipboard
    verification._VerifyTemplate = verify
    verification._eden_colony_templates = True


install_colony_template_compatibility()
