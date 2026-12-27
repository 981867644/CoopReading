# Coop Reading 1.4.1 ｜《漫漫长夜》联机读书加速补丁

**已经能用 Sky Co-op Reborn 联机？** 退出游戏，解压本包，把 Mods 文件夹中的 CoopReading.dll 放入游戏的 Mods 文件夹，重新启动游戏即可。

**还没装联机 Mod？** 请先完成下面的前置安装。单独复制本补丁无法开启联机。只玩原版单人的玩家无需安装，原版本来就支持阅读技能书时加速。

## 1. 这个补丁做什么

让正在阅读技能书的玩家也算作 SkyCoop 的“工作中”玩家。

## 2. 安装前先确认版本

本补丁按下列 Windows 64 位环境编译。其他版本尚未验证，特别是同样显示 1.0.0 的不同 SkyCoop 构建也可能有差异。

| 组件 | 本次使用的版本与用途 |
| --- | --- |
| The Long Dark（Steam） | 2.61，游戏本体 |
| [MelonLoader](https://github.com/LavaGang/MelonLoader) | 0.7.5 Open-Beta，负责加载 DLL |
| [Sky Co-op Reborn](https://github.com/Filigrani/SkyCoop/tree/Reborn) | 1.0.0（**Reborn Public Beta 1**），提供联机、工作状态和时间同步 |

**安装顺序**

1. 在 Steam 库右击《漫漫长夜》，选择“管理 → 浏览本地文件”。看到 tld.exe 的文件夹就是游戏根目录。不要选 tld_Data。
2. 退出游戏。解压本包，将 Mods/CoopReading.dll 复制到游戏根目录下的 Mods 中，与 SkyCoopClient.dll 放在一起。不要把压缩包、源码或整个解压目录塞进 Mods。
3. 房主和每位打算读书的玩家都建议安装同一版本。只装在房主电脑上不会给其他玩家自动安装。独立服务器端无需装本补丁，客户端原有 SkyCoopServer.dll 请保留。

安装后应能看到以下文件（省略其他文件）：

    TheLongDark/
        tld.exe
        MelonLoader/
        Mods/
            SkyCoopClient.dll
            SkyCoopServer.dll
            CoopReading.dll

## 3. 免责声明

本mod全部由AI完成，mod使用中造成的所有损失性BUG自己承担！