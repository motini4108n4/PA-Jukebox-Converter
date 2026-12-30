# Building from this repository

Application source is in source/, ROM extraction adapter in rom-adapter/, and Dolphin changes in direct-native/. The three exact third-party corresponding source archives are included in the v1.0 release asset PA_Jukebox_Converter_v1.0_Corresponding_Source.zip. Extract those archives into corresponding-source/ and verify them using corresponding-source/SHA256SUMS.txt. The pinned source archives are not duplicated in Git. Review the included build scripts before building.

In Windows PowerShell, run source/build.ps1 with an empty output directory for the managed GUI and converter. The native build entry point is build_direct_native.ps1, using the matching base archive and overlays. The separately distributed Visual C++ x64 Redistributable is required on systems without the runtime. See README.en.md, LICENSE_SCOPE.md and licenses/.
