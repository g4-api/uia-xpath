# Module 1: Build and launch the fixture

[⬅ Back to overview](README.md)

⏱️ **About 5 minutes**

In this module, you will:

- Build the console and Windows test application together.
- Open a predictable control tree and keep it available for the next exercises.

---

## Step 1: Build the Release configuration

Open **PowerShell** in the folder containing `Uia.Xpath.slnx`. Check the SDK version before building.

```powershell
dotnet --version
dotnet build Uia.Xpath.slnx -c Release | Select-Object -Last 6
```

The build restores packages, compiles the library and creates the programs used in this path. Look for **Build succeeded** and zero errors. If the summary reports errors, rerun the build without the pipe to see the full messages.

> **📝 Note:** The repository’s `global.json` selects a .NET 10 SDK. If you see an SDK error, [check the installed versions](troubleshooting.md#the-build-cannot-find-a-compatible-sdk).

![PowerShell shows a successful Release build with zero warnings and errors.](images/01-build.png)

---

## Step 2: Open the two-row test application

A fixture is a controlled example with known data. Start one copy of the fixture and keep its process handle in `$fixture` so you can close that exact window later.

```powershell
$app = '.\tests\Uia.Xpath.TestApplication\bin\Release\net10.0-windows\Uia.Xpath.TestApplication.exe'
$fixture = Start-Process -FilePath $app -PassThru
$cli = '.\src\Uia.Xpath.Console\bin\Release\net10.0-windows\Uia.Xpath.Console.exe'
$target = 'Uia.Xpath.TestApplication'
$query = @('--process', $target, '--evaluate', '--xpath')
```

Wait for **Row 0** and **Row 1**. Each group has a **Save** button, a second button and an editable field. The masked field below the groups lets the tests check password protection. Leave the values unchanged.

Keep this PowerShell session open. In the following modules, `& $cli` runs the console and `@query` passes the four arguments you just saved. You can switch back to PowerShell with **Alt+Tab**.

![The borderless fixture has two groups, two Save buttons, Value 0 and Value 1 fields, and a masked field.](images/01-fixture.png)

---

## ✔ Check your work

- [ ] The Release build completed without errors.
- [ ] You see exactly one fixture window with two rows.
- [ ] The same PowerShell session still holds `$fixture`, `$cli`, `$target` and `$query`.

---

**Next up** 👉 [Module 2: Find and inspect elements](02-find-elements.md).
