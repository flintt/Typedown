# Build and run Typedown from source

The editor runs inside the Windows app's WebView2. Muya renders the formatted document and CodeMirror provides the Markdown source view.

## First build on Windows

Install Git, the .NET 10 SDK, Node.js 20 and Yarn Classic (1.x). In PowerShell, clone the repository and build the editor and the x64 desktop app.

```powershell
git clone https://github.com/flintt/Typedown.git
Set-Location Typedown
Push-Location Dev\Typedown.Editor
yarn install --frozen-lockfile
yarn build
Pop-Location
dotnet build Dev\Typedown\Typedown.csproj -c Debug_Local -p:Platform=x64
.\Dev\Typedown\bin\x64\Debug_Local\net10.0-windows10.0.26100.0\win-x64\Typedown.exe
```

Yarn copies the Mermaid assets as part of the build. The bundle is written to `Dev/Typedown/Resources/Statics`, where `Debug_Local` loads it. On an ARM64 PC, use `-p:Platform=ARM64` and replace `x64` and `win-x64` in the executable path with `ARM64` and `win-arm64`.

## Work on the editor

For live reload, run `yarn start` in `Dev/Typedown.Editor` and leave that terminal open. In a second terminal at the repository root, build and launch the desktop app with the `Debug` configuration. It connects to the development server at `http://localhost:3000/`.

To run the editor unit tests once, use `yarn test --watchAll=false --runInBand` in `Dev/Typedown.Editor`. Browser integration checks use the built bundle. [Test guide](../../docs/testing.md)

For a Release build, an installer or a sideloadable MSIX, see the [Windows packaging guide](../../PACKAGING.md).
