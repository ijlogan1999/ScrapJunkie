# Setup status (cloud build environment)

| Tool | Status | Notes |
|---|---|---|
| .NET SDK 8.0.134 | Working | Installed from Ubuntu packages. `dotnet test` runs the sim tests. |
| Blender 5.3.1 (headless) | Working | blender.org downloads are blocked here, so Blender is installed as its official Python module (`pip install bpy`). Scripts run with `python3 script.py`, which is equivalent to `blender --background --python script.py`. On your PC either form works. |
| ffmpeg, sox, numpy, scipy | Working | Used to synthesize and process sound effects. |
| Unity Editor | Not available | Unity's download servers are not reachable from this environment and the editor needs an interactive license sign-in. See SETUP_NEEDED.md. |

Because Unity is not available in the cloud, the project is built so that it sets itself up the
first time you open it in Unity on your PC (see SETUP_NEEDED.md and README.md).
