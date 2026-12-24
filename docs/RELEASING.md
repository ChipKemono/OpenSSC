# Releasing

A release is made by GitHub Actions, from what is on `main`:

1. On GitHub, open **Actions › Release › Run workflow**. Enter a version such as `1.0.0`, or `1.0.0-beta.1` for a pre-release. Or run `gh workflow run release.yml -f version=1.0.0`.
2. After some minutes a draft is on the **Releases** page. Edit its notes if you like, then choose **Publish release**. That also creates the tag `v1.0.0`.

To publish without a draft, untick **Make a draft**, or add `-f draft=false`.

If any step fails, nothing is released. Run it again with the same version; it replaces a draft that is already there. A version that was published can't be used again.

## What it does

`.github/workflows/release.yml` runs all the tests, and at the same time builds:

| File | Made by |
| --- | --- |
| `OpenSSC-<version>-windows-x64-setup.exe` | Inno Setup, `packaging/windows/openssc.iss` |
| `OpenSSC-<version>-windows-x64.zip` | `packaging/windows/build.ps1` |
| `OpenSSC-<version>-linux-x64.rpm` and `.deb` | nfpm, `packaging/linux/nfpm.yaml` |
| `OpenSSC-<version>-linux-x64.tar.gz` | `packaging/linux/build.sh` |
| `SHA256SUMS` | The workflow |

All of them include .NET. The workflow installs and removes the Windows installer and the Linux packages, and on Linux also starts OpenSSC. It doesn't try a real device, and it doesn't start the app on Windows.

The notes list the commits since the last release, so a commit's first line is what users read.

## Making the packages on your own PC

```
packaging/linux/build.sh 1.0.0                    # needs nfpm
packaging/windows/build.ps1 -Version 1.0.0        # needs Inno Setup 6.3 or later
```

They end up in `artifacts/`. The version comes from the command; `Version` in `Directory.Build.props` is only for other builds.
