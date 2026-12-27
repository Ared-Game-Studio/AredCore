# Ared Core Package

AredCore is a Unity package that provides a set of reusable core modules and embedded third‑party utilities commonly used across Ared Game Studio projects.


## Modules

### 1) AutoSheetData
> **AutoSheetData** helps you fetch and manage structured data (google sheet and excel) and make it usable inside Unity.
>
> 📖 [AutoSheetData Documentation](Runtime/AutoSheetData/README.md)



### 2) AudioManager
> **AudioManager** provides a simple way to play and control audio in your game.



### 3) LocalNotification
> **LocalNotification** enables scheduling and managing local notifications on Android and IOS.



### 4) UIMotion
> **UIMotion** provides ready-to-use DOTween-powered open/close and looping UI animations for screens (`UiScreenMotion` with root, staggered sequence, and solo element support) and individual UI elements (`UiElementMotion`), including Fade, Slide, Scale, Rotate, Flip, and Point-to-Point Movement.



### 5) TimeManager
> **TimeManager** provides reliable, tamper-resistant UTC time for Unity games without a backend server—featuring configurable primary/fallback endpoints, monotonic local timekeeping, clock anomaly detection, and gameplay helpers for IAP validation, daily tasks, and idle earnings.
>
> 📖 [TimeManager Documentation](Runtime/TimeManager/README.md)



### 6) Agent Toolkit (Editor only)

Open **Ared > Agent Toolkit > Open Dashboard**. **Check for Updates** downloads `agent-toolkit.zip` from the latest private [AgentToolkit release](https://github.com/Ared-Game-Studio/AgentToolkit/releases/latest). Unity needs GitHub CLI (`gh`) on its PATH and read access via `gh auth login`. Alternatively download the release asset in a browser and use **Open Release ZIP**. Only use trusted studio releases, not the source archive. No credentials are stored by the package.

Review the version and file list before choosing **Install Guidelines and Skills** or **Synchronize**. The menu shortcuts only open a preview. No download or project write runs at startup. **Validate Installation** checks local files offline against `.agents/ared-toolkit.lock`. Review and commit the lock with the guidelines, instructions, skills and notices. Other contributors and cloud agents then need only the repository.

`AGENTS.md` is managed as one file, never split or appended. A differing existing file or edited managed file blocks synchronization. Back up changes and reconcile them with the studio release before retrying. Missing files can be restored; retired files are removed only if unchanged. After an interrupted update, review the working tree and preview the same release again. Installing locally does not enroll the project in automatic PRs.

## External Packages & Libraries

AredCore may include or depend on the following external utilities and SDKs (embedded or integrated as dependencies):

### External Dependency Manager for Unity (EDM4U)
> https://github.com/googlesamples/unity-jar-resolver

### Facebook SDK
> https://github.com/facebook/facebook-sdk-for-unity

### GameAnalytics SDK

> https://github.com/GameAnalytics/GA-SDK-UNITY

### Vibration 
> https://github.com/BenoitFreslon/Vibration

### NaughtyAttributes
> https://github.com/dbrizov/NaughtyAttributes

### DOTween
> https://dotween.demigiant.com/



## Installation



### Option A: Install via Git URL (recommended)

1. Open **Unity** → **Window** → **Package Manager**
2. Click the **+** button (top left)
3. Select **Add package from git URL...**
4. Paste:

```text
https://github.com/Ared-Game-Studio/AredCore.git
```

If you need a specific version:

```text
https://github.com/Ared-Game-Studio/AredCore.git#v1.0.0
```




### Option B: Add to `Packages/manifest.json`

In your Unity project, edit `Packages/manifest.json` and add:

```json
{
  "dependencies": {
    "co.aredstudio.core": "https://github.com/Ared-Game-Studio/AredCore.git"
  }
}
```


### Option C: Git clone

1. Clone the repository:
```bash
git clone https://github.com/Ared-Game-Studio/AredCore.git
```

2. Embed into your project** by copying into `Packages/` folder.

