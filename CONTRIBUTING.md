# Contributing to VL.Fuse

Thank you for your interest in contributing to VL.Fuse! This guide will help you get started.

## Getting Started

### Prerequisites

- [vvvv gamma](https://visualprogramming.net/) 8.0 for Windows x64
- A .NET 10 compatible IDE such as Visual Studio or Rider
- .NET 10 SDK (10.0.200 or newer for packing)
- Git with Git LFS

### Setting Up Development Environment

1. Clone the repository:
   ```bash
   git clone --branch 1.1 https://github.com/TheFuseLab/VL.Fuse.git
   cd VL.Fuse
   ```

2. Build the libraries and tests.
   ```bash
   git lfs pull
   dotnet build src/Fuse/Fuse.sln -c Release
   ```

3. Open vvvv gamma 8 and reference the local VL.Fuse package. Check which copy gamma resolved before editing a help patch. Keep the checkout and the installed NuGet package in separate test projects.
4. To reproduce a release, check out its published tag before building. For export tests, use the packed NuGet version in a project outside the checkout. Verify the FBX loader and the font atlas tool on the target machine.

## How to Contribute

### Adding a New Shader Node

1. **Create the C# class** in `src/Fuse/`:

   ```csharp
   namespace Fuse;

   public class MyNewOperation<T> : ResultNode<T> where T : struct
   {
       public MyNewOperation(NodeContext nodeContext, ShaderNode<T> input)
           : base(nodeContext, "MyNewOperation")
       {
           SetInputs(new AbstractShaderNode[] { input });
       }

       protected override string ImplementationTemplate()
       {
           return "myShaderFunction(${arguments})";
       }
   }
   ```

2. **Add SDSL function** (if needed) in `vl/shaders/`:

   ```hlsl
   // In appropriate FuseCommon*.sdsl or new file
   float myShaderFunction(float input)
   {
       return input * 2.0;
   }
   ```

3. **Create VL node** by exposing the C# class in the appropriate `.vl` file

4. **Add help patch** in `help/[Category]/`:
   - Create a reference patch showing basic usage
   - Add a HowTo patch for common use cases
   - Open the [live preview comparisons](docs/HelpPreviews.vl) in gamma to see the four formats on a single canvas.
   - Follow the [help patch guide](docs/HelpPatches.md) and adapt a [working template](docs/HelpTemplates/). Try the documented change and restore the starting value before publishing.
   - Choose a unique filename that describes the result. For example, `Example Steer Particles with Optical Flow.vl` distinguishes steering from emission.

### Adding a New SDSL Function

1. Identify the appropriate shader file in `vl/shaders/`
2. Add the function with documentation:

   ```hlsl
   // @purpose: Brief description of what this does
   // @param paramName: What this parameter represents
   // @returns: What the function returns
   float3 myNewFunction(float3 position, float scale)
   {
       return position * scale;
   }
   ```

3. Create a C# node to expose it (see above)

### Modifying Existing Code

1. Read the existing code first
2. Understand the dependencies and callers
3. Make minimal, focused changes
4. Test with existing help patches
5. Update documentation if behavior changes

## Code Style

### Commit Messages

Use conventional commits for clear history:

```
feat(compute): add parallel reduction support
fix(sdf): correct smooth union calculation
docs(help): add SDF boolean operations tutorial
refactor(core): simplify visitor traversal
test(noise): add Perlin noise validation patch
chore(build): update Stride dependency
```

Format: `type(scope): description`

Types:
- `feat` - New feature
- `fix` - Bug fix
- `docs` - Documentation only
- `refactor` - Code change that neither fixes a bug nor adds a feature
- `test` - Adding or modifying tests
- `chore` - Build process or auxiliary tool changes

### Code Conventions

See [PATTERNS.md](PATTERNS.md) for detailed patterns. Key points:

- `NodeContext` is always the first constructor parameter
- Use `SetInputs()` to set node inputs
- Register dependencies via `AddProperty()`
- Follow existing naming conventions

### Documentation

- Add XML documentation to public classes and methods
- Create help patches for new features
- Update ARCHITECTURE.md for architectural changes
- Add ADR for significant design decisions

## Testing

### Automated checks for gamma 8.0

Run these commands from the repository root on Windows with .NET 8 and an SDK that supports C# 13 or later.

```powershell
dotnet test PatchTests/PatchTests.csproj -c Release
dotnet test VLTests/VLTests.csproj -c Release
```

The first command runs the C# tests. The octree tests use `resources/models/Tree.ply` from Git LFS. Set `FUSE_TEST_PLY` to an absolute path to test another point cloud. The two FBX integration tests require local assets and explicit selection.

The second command builds Fuse and Fuse.IO, then checks the VL documents in the package root, `vl` and `help`. The test host loads Stride and its shader assets from gamma. Keep the compiler checks in their own test project so C# dependencies cannot override gamma's assemblies. Set `VVVV_EXE` to the path of `vvvv.exe` if gamma 8.0 is installed outside the default location. The compiler checks do not run the patches or verify GPU output.

### Testing a release package

Run `pwsh -File deployment/Pack.ps1` from the repository root. The script builds both libraries and checks the package in `artifacts` against the files in the checkout. Use `-Version` to override the version in the nuspec.

For a clean install test, use a project outside the repository. Add the artifacts directory as a package source, reference the selected version of VL.Fuse and export a copy of the ValueNoise example with gamma 8. Check the output on a machine without the source checkout. Test rendering, FBX loading and font atlas generation before publishing.

Run `.github/workflows/main.yml` on the release branch with `publish=false`. Download the `VL.Fuse` artifact and verify the SHA-256 of the `.nupkg` against the run summary. The artifact ZIP has a different checksum.

### Check help exports

Run `pwsh -File PatchTests/Test-HelpBundle.ps1` to exercise the copy step and check the resource paths of the help collection. Run `./deployment/New-HelpBundle.ps1 -Audit` for one row per patch. The Files column counts distinct files referenced directly, including files in directory inputs. Shared library resources are checked separately.

For a real export, install the locally packed version in a test profile and run this check in PowerShell 7. Point the first argument at that installed version. Use a new destination and the same package sources you used to restore it.

```powershell
./PatchTests/Test-HelpExport.ps1 -PackageDirectory "$env:NUGET_PACKAGES/vl.fuse/$version" -Destination D:/Exports/FuseCheck -PackageSources "$feed;https://api.nuget.org/v3/index.json"
```

The check exports ValueNoise and the DrawShader particle example with Gamma 8. It verifies all three managed assemblies and checks that only the particle export contains the expected JPEG. The MSBuild rule uses the original project name. If you rename the project, include the texture yourself or use the bundle script with the original name.

For other exports follow the README with the matching package version. Move the entire bundle away from the inputs before starting the executable. In the DrawShader particle example look for moving colored particles. The application can start with a nearly black window when `resources/textures/thuglee-03.jpg` is missing.

### Trusted Publishing

The `nuget` environment must allow the release branch. Set its `NUGET_USER` variable to the NuGet profile name that owns the policy. Configure [NuGet Trusted Publishing](https://www.nuget.org/account/trustedpublishing) for repository `TheFuseLab/VL.Fuse`, workflow file `main.yml` and environment `nuget`. Limit the policy to new versions of `VL.Fuse`. Only the publish job requests a short-lived credential through GitHub OIDC.

Use the same commit, explicit version, successful build run ID and SHA-256 of the downloaded `.nupkg` for both operations. If the branch moves, build and verify the new commit first. Select the release branch explicitly because the default branch can have different inputs.

1. Test the login with `check_login=true` and `publish=false`. This verifies the artifact and requests a temporary key. It skips the push even if both flags are set. A successful login does not test the package's write permission.
2. To release the verified file, dispatch again with `publish=true` and `check_login=false`. This uses the same artifact without rebuilding it.

```sh
gh workflow run main.yml --ref "$RELEASE_BRANCH" -f version="$VERSION" -f source_run="$BUILD_ID" -f sha256="$SHA256" -f check_login=true -f publish=false
```

### Manual Testing

1. Open vvvv gamma
2. Load relevant help patches
3. Test with various input combinations
4. Verify GPU output is correct

### Validation Checklist

- [ ] Node compiles without errors
- [ ] Generated SDSL is valid
- [ ] Shader compiles in Stride
- [ ] Visual output matches expected behavior
- [ ] Performance is acceptable
- [ ] Help patch works correctly

## Pull Request Process

1. **Create a branch** from `1.0`:
   ```bash
   git checkout -b feature/my-new-feature
   ```

2. **Make your changes** following the code style guidelines

3. **Test thoroughly** using help patches

4. **Commit** with conventional commit messages

5. **Push** and create a Pull Request

6. **Fill out the PR template** completely

7. **Address review feedback** promptly

### PR Requirements

- Clear description of changes
- Affected domains identified
- Breaking changes noted
- Help patches added/updated for new features
- All existing patches still work

## Questions?

- Open an issue for bugs or feature requests
- Join the [Element chat](https://app.element.io/#/room/#VL.Fuse:matrix.org) for discussions
- Check existing issues before creating new ones

## License

By contributing, you agree that your contributions will be licensed under the MIT License.
