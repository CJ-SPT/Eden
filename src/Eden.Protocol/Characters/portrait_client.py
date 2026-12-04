"""Build 3662168: use local portraits and logo defaults for Eden accounts.

Installed by the signed login expression before character selection.
"""
from os.path import exists
from blue import paths
from eve.client.script.ui.services.evePhotosvc import EvePhoto


def get_creator_portrait(charID, size):
    # AddPortrait saves the submitted image at 512 and 256 pixels. Local and
    # Guests request 32 pixels, so reuse the larger image at display size.
    for cachedSize in ((256, 512) if size <= 256 else (512, 256)):
        path = 'cache:/Pictures/Characters/%s_%s.jpg' % (charID, cachedSize)
        filename = paths.ResolvePath(path)
        if filename and exists(filename):
            return path
    return None


def announce_portrait(charID, size, path):
    sm.ScatterEvent('OnPortraitCreated', charID, size)


def get_portrait(self, charID, size, sprite=None, orderIfMissing=True,
                 callback=False, allowServerTrip=True, blocking=False,
                 fullPoseSetup=False):
    size = self.FindBestPortraitSize(size)
    path = get_creator_portrait(charID, size) or self._GetCachedScenePortrait(charID, size)
    # These switches control the image-server path. The native scene fallback
    # queues local rendering even when downloading images is disabled.
    if not path:
        if blocking:
            # The pinned blocking path always restores the submitted portrait pose.
            path = self.RenderPortraitFromScene(charID, size, fullPoseSetup=True)
        else:
            if callback and not getattr(self, '_eden_portrait_notifications', False):
                self.on_scene_portrait_rendered.connect(announce_portrait)
                self._eden_portrait_notifications = True
            default = self.GetPortraitDefaultIcon(size)
            if sprite is not None and not sprite.destroyed:
                sprite.LoadTexture(default)
            self._QueueScenePortrait(charID, size, sprite, callback)
            # GetOwnerLogo interprets a non-None result as a finished portrait
            # and suppresses the completion callback for other waiting rows.
            return None if sprite is not None and callback else default
    if path:
        if sprite is not None and not sprite.destroyed:
            sprite.LoadTexture(path)
        return path
    return self.GetPortraitDefaultIcon(size)


def load_default_owner_logo(sprite, path):
    if sprite is not None and not sprite.destroyed:
        sprite.LoadTexture(path)
    return path


def get_corporation_logo(self, corpID, size, sprite=None, orderIfMissing=True, callback=False):
    if self.GetImageServerURL('imageserverurl', self.defaultImageServerForUser) is None:
        return load_default_owner_logo(sprite, 'res:/UI/Texture/defaultCorporation.dds')
    return native_corporation_logo(self, corpID, size, sprite, orderIfMissing, callback)


def get_alliance_logo(self, allianceID, size, sprite=None, orderIfMissing=True, callback=False):
    if self.GetImageServerURL('imageserverurl', self.defaultImageServerForUser) is None:
        return load_default_owner_logo(sprite, 'res:/UI/Texture/defaultAlliance.dds')
    return native_alliance_logo(self, allianceID, size, sprite, orderIfMissing, callback)


if not getattr(EvePhoto.GetPortrait, '_eden_local_portrait', False):
    native_corporation_logo = EvePhoto.GetCorporationLogo
    native_alliance_logo = EvePhoto.GetAllianceLogo
    EvePhoto.GetCorporationLogo = get_corporation_logo
    EvePhoto.GetAllianceLogo = get_alliance_logo
    get_portrait._eden_local_portrait = True
    EvePhoto.GetPortrait = get_portrait
