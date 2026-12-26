#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
让样例在 Unity 2022.3 与 Unity 6 上都能正常显示文字。

Unity 6 的 TextMesh Pro 给几个序列化字段改了名，2022.3 只认旧名，读不到时字体、表情不显示，长台词不换行。
这里在新名字后面补一份旧名字：两个版本各读各的，互不影响。
**在 Unity 6 里改过样例的对话 UI、字体或表情图集之后，旧名字会被清掉，重跑一遍本脚本。**

用法（仓库根目录下）：
    python "Packages/com.ale.vnframework/Tools~/verify/legacy_tmp_fields.py"
"""

import glob
import os
import re
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), *[".."] * 4))
SAMPLES = ["Packages/com.ale.vnframework/Samples~/VN Framework Demo",
           "Assets/Samples/Ale VN Framework/1.0.0/VN Framework Demo"]


def add_legacy_names(text):
    # 换行方式：旧版是开关，1 与 2 是换行，0 与 3 是不换行
    text = re.sub(r"(?m)^  m_TextWrappingMode: (\d)(\r?\n)(?!  m_enableWordWrapping:)",
                  lambda m: "%s  m_enableWordWrapping: %d%s" % (m.group(0), m.group(1) in "12", m.group(2)), text)
    if "m_FaceInfo:" not in text:
        return text
    # 字体与表情图集的材质
    text = re.sub(r"(?m)^  m_Material: (\{fileID: -?\d+\})(\r?\n)(?!  material:)",
                  lambda m: "%s  material: %s%s" % (m.group(0), m.group(1), m.group(2)), text)
    # 表情图集的字形表：整段照抄一份
    if "TMP_SpriteAsset" in text and "  m_SpriteGlyphTable:" not in text:
        text = re.sub(r"(?ms)^  m_GlyphTable:.*?(?=^  \w)",
                      lambda m: m.group(0) + m.group(0).replace("m_GlyphTable:", "m_SpriteGlyphTable:", 1), text)
    return text


def update(folder, write=True):
    """返回缺旧名字的文件；write 为真时一并补上。"""
    changed = []
    for path in glob.glob(os.path.join(REPO, folder, "**/*"), recursive=True):
        if not path.endswith((".prefab", ".unity", ".asset")):
            continue
        with open(path, encoding="utf-8", newline="") as f:
            old = f.read()
        new = add_legacy_names(old)
        if new == old:
            continue
        changed.append(os.path.relpath(path, REPO))
        if write:
            with open(path, "w", encoding="utf-8", newline="") as f:
                f.write(new)
    return changed


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    for sample in SAMPLES:
        for name in update(sample):
            print("已补：" + name)
    print("完成")
