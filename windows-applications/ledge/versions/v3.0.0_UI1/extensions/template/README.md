# Extension template

A complete, working extension to copy: one tool with a bar counter, a panel and a settings page.

1. Copy this folder and rename it.
2. Rename `MyName.MyTool.csproj`, and change `AssemblyName`, `RootNamespace`, `ExtensionId` in it.
3. In `extension.json` change `id`, `name`, `publisher`, `description`, `assembly`, `entry` and the tool.
4. Write your tool in `MyExtension.cs`.
5. `dotnet build` (inside the Ledge source tree) makes `out/net8.0/<id>.ledgeext`.
6. Ledge › Settings › Extensions › Install from file.

Everything is explained in `../CREATING_EXTENSIONS.md`.
