"""Puts an app into a disk image, next to the Applications folder and with the first steps behind them.

    python tools/dmg.py <app> <background.png, with its @2x next to it> <file.dmg>
"""
import os, sys
import dmgbuild

app, cover, out = sys.argv[1:]
if os.path.exists(out):
    os.remove(out)
dmgbuild.build_dmg(out, "FaceNotch", settings={
    "format": "ULMO",
    "files": [(app, "FaceNotch.app")],
    "symlinks": {"Applications": "/Applications"},
    "icon": os.path.join(app, "Contents/Resources/AppIcon.icns"),
    "background": cover,
    "window_rect": ((200, 160), (640, 468)),
    "default_view": "icon-view",
    "show_status_bar": False, "show_tab_view": False, "show_toolbar": False, "show_pathbar": False, "show_sidebar": False,
    "icon_size": 112, "text_size": 13,
    "icon_locations": {"FaceNotch.app": (165, 145), "Applications": (475, 145)},
    # No hide_extensions: that writes on the app after it was signed, and macOS takes the signature as broken.
})
