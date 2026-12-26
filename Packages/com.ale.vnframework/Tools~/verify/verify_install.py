#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
全新工程安装验证：在临时目录按 README 的「安装」搭一个空工程，用指定版本的 Unity 编译、跑测试、
导入并登记样例、出 Windows 包，再运行这个包把示例剧情从头播到尾。发版前跑一遍。

用法（仓库根目录下）：
    python "Packages/com.ale.vnframework/Tools~/verify/verify_install.py" <Unity.exe> <输出目录>

需要本机已有：
- Dialogue System：默认取 Assets/PluginsIgnore/Pixel Crushers。拷贝时去掉它原有的 asmdef，换上 Docs~/Setup 里的那一套，
  顺带验证那份说明；它自带的 Demo 与本包无关，不拷。
- toolkit 与动画模拟器：默认取同级目录的两个仓库。
- Spine：默认取本工程 Library/PackageCache 里的副本。

临时工程约 2 GB，看完结果自行删除。
"""

import glob
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PKG = os.path.abspath(os.path.join(HERE, "..", ".."))
REPO = os.path.abspath(os.path.join(PKG, "..", ".."))
SIBLINGS = os.path.dirname(REPO)

# README 样例前置清单里的包。版本取各自编辑器自带的推荐版本
COMMON = {"com.unity.modules." + m: "1.0.0" for m in (
    "ai animation assetbundle audio director imageconversion imgui jsonserialize particlesystem physics physics2d "
    "screencapture tilemap ui uielements unitywebrequest unitywebrequestassetbundle unitywebrequestaudio "
    "unitywebrequesttexture video").split()}
BY_VERSION = {
    "2022": {"com.unity.render-pipelines.universal": "14.0.12", "com.unity.ugui": "1.0.0", "com.unity.textmeshpro": "3.0.7",
             "com.unity.inputsystem": "1.14.0", "com.unity.addressables": "1.22.3", "com.unity.test-framework": "1.1.33"},
    "6000": {"com.unity.render-pipelines.universal": "17.3.0", "com.unity.ugui": "2.0.0",
             "com.unity.inputsystem": "1.19.0", "com.unity.addressables": "2.9.1", "com.unity.test-framework": "1.6.0"},
}
DEFINES = "TMP_PRESENT;USE_NEW_INPUT;ATK_TMP;ATK_ADDRESSABLE;ASS_SPINE"


def copy(src, dst, *ignore):
    shutil.copytree(src, dst, ignore=shutil.ignore_patterns(*ignore), dirs_exist_ok=True)


def create(project, version):
    packages = os.path.join(project, "Packages")
    copy(PKG, os.path.join(packages, "com.ale.vnframework"), "Docs~", "Samples~", "Tools~")
    copy(os.path.join(SIBLINGS, "unity-ale-toolkit/Packages/com.ale.toolkit"), os.path.join(packages, "com.ale.toolkit"), "*~")
    copy(os.path.join(SIBLINGS, "unity-ale-anim-simulator/Packages/com.ale.animsimulatorsystem"),
         os.path.join(packages, "com.ale.animsimulatorsystem"), "*~")
    for name in ("spine-csharp", "spine-unity"):
        cached = glob.glob(os.path.join(REPO, "Library/PackageCache/com.esotericsoftware.spine.%s@*" % name))[0]
        copy(cached, os.path.join(packages, "com.esotericsoftware.spine." + name))

    crushers = os.path.join(project, "Assets/Plugins/Pixel Crushers")
    copy(os.path.join(REPO, "Assets/PluginsIgnore/Pixel Crushers"), crushers, "*.asmdef", "*.asmdef.meta", "Demo", "Demo.meta")
    copy(os.path.join(PKG, "Docs~/Setup/PixelCrushers"), crushers, "README.md")

    sample = "Assets/Samples/Ale VN Framework/verify/VN Framework Demo"
    copy(os.path.join(PKG, "Samples~/VN Framework Demo"), os.path.join(project, sample))
    copy(HERE, os.path.join(project, "Assets/Editor"), "*.py", "VerifyProbe.cs")
    copy(HERE, os.path.join(project, "Assets"), "*.py", "VerifySetup.cs")

    dependencies = dict(COMMON, **BY_VERSION[version.split(".")[0]])
    write(os.path.join(packages, "manifest.json"),
          '{"dependencies":{%s}}' % ",".join('"%s":"%s"' % kv for kv in sorted(dependencies.items())))
    write(os.path.join(project, "ProjectSettings/ProjectVersion.txt"), "m_EditorVersion: %s\n" % version)
    write(os.path.join(project, "ProjectSettings/ProjectSettings.asset"),
          "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!129 &1\nPlayerSettings:\n  serializedVersion: 26\n"
          "  companyName: Verify\n  productName: VnVerify\n  runInBackground: 1\n  activeInputHandler: 1\n"
          "  scriptingDefineSymbols:\n    Standalone: " + DEFINES + "\n")


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def read(path):
    if not os.path.isfile(path):
        return ""
    with open(path, encoding="utf-8", errors="replace") as f:
        return f.read()


def unity(exe, project, step, *args):
    log = os.path.join(project, "VerifyOut", step + ".log")
    os.makedirs(os.path.dirname(log), exist_ok=True)
    code = subprocess.call([exe, "-batchmode", "-projectPath", project, "-logFile", log] + list(args))
    errors = sorted(set(re.findall(r"^.*error CS\d+.*$", read(log), re.M)))
    print("%s：退出码 %d，编译错误 %d 条" % (step, code, len(errors)))
    for line in errors[:15]:
        print("    " + line[:220])
    return code == 0 and not errors


def tests(exe, project, platform):
    result = os.path.join(project, "VerifyOut", platform + ".xml")
    unity(exe, project, platform, "-runTests", "-testPlatform", platform, "-testResults", result)
    text = read(result)
    summary = re.search(r"<test-run [^>]*", text)
    if summary:
        print("    " + " ".join(re.findall(r'(?:total|passed|failed)="\d+"', summary.group(0))))
        for name in re.findall(r'<test-case [^>]*fullname="([^"]+)"[^>]*result="Failed"', text):
            print("    失败：" + name)


def main():
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    exe, project = sys.argv[1], os.path.abspath(sys.argv[2])
    version = re.search(r"\d{4}\.\d+\.\d+\w*", exe).group(0)
    if os.path.exists(project) and os.listdir(project):
        sys.exit("输出目录不是空的：" + project)

    create(project, version)
    print("Unity %s → %s" % (version, project))
    if not unity(exe, project, "准备", "-executeMethod", "VerifySetup.Prepare"):
        sys.exit(1)
    tests(exe, project, "EditMode")
    tests(exe, project, "PlayMode")
    unity(exe, project, "出包", "-quit", "-executeMethod", "VerifySetup.Build")
    print(read(os.path.join(project, "VerifyOut/build.txt")))

    player = os.path.join(project, "VerifyOut/Demo/Demo.exe")
    if os.path.isfile(player):
        out = os.path.join(project, "VerifyOut")
        subprocess.call([player, "-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720",
                         "-logFile", os.path.join(out, "player.log"), "-probe", out], timeout=150)
        print(read(os.path.join(out, "probe.txt")))
        print("截图在 " + out)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main()
