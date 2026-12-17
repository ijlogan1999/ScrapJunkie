# What you need to do (Unity is not available in the cloud)

The cloud environment cannot download or license the Unity Editor, so nothing in Unity could be
run or built there. All gameplay logic is tested outside Unity with `dotnet test`, but you need to
open the project on your PC to play it.

1. Install **Unity Hub**, then install **Unity 6.3 LTS (6000.3.x)** with the
   **Windows Build Support** module (and WebGL if you want web builds). A newer Unity 6 LTS also
   works; Unity will offer to upgrade the project.
2. Clone or pull this repository: `git clone https://github.com/ijlogan1999/ScrapJunkie`
3. In Unity Hub choose **Add > Add project from disk** and pick the repository folder. Open it.
   The first import takes a few minutes while Unity downloads URP and the Input System.
4. If Unity asks to enable the new Input System backend and restart, click **Yes**.
5. On first open the project sets itself up (creates the scene, render pipeline assets and
   materials). If it did not, run **Scrap Circuit > Setup Project** from the top menu.
6. Open `Assets/Scenes/Main.unity` if it is not already open, and press **Play**.
7. To make a Windows build: **Scrap Circuit > Build All**. The build appears in `Builds/Windows/`.

If you see any red errors in the Unity Console, copy the first few and send them back in the
thread; they will be fixed first.

Optional, to let the cloud environment run Unity itself in future sessions: add a cloud
environment in Project settings whose network access allows `unity.com`, `unity3d.com`,
`download.unity3d.com` and `public-cdn.cloud.unity3d.com`, and provide a Unity license file
(`.ulf`) as an environment secret. Without that, this manual step stays necessary.
