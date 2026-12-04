# Kat Kat Unity batch yardımcısı. Kullanım (proje kökünden):
#   powershell -ExecutionPolicy Bypass -File tools/unity.ps1 setup
#   powershell -ExecutionPolicy Bypass -File tools/unity.ps1 test-edit
#   powershell -ExecutionPolicy Bypass -File tools/unity.ps1 test-play [-All] [-Seed N]   (varsayılan: her 100 bölümden 5, toplam 50)
#   powershell -ExecutionPolicy Bypass -File tools/unity.ps1 test-play-visible [-Speed 2] [-Filter AllLevels]   (pencereli, izlenebilir)
#   powershell -ExecutionPolicy Bypass -File tools/unity.ps1 validate-levels
#   powershell -ExecutionPolicy Bypass -File tools/unity.ps1 build-android
#   powershell -ExecutionPolicy Bypass -File tools/unity.ps1 build-windows
# Unity editörü açıkken batch komutları aynı projeyi açamaz; önce editörü kapat.
param([Parameter(Mandatory=$true)][string]$Command, [double]$Speed = 2, [string]$Filter = "", [switch]$All, [int]$Seed = 0)
# test-play: varsayılan her 100 bölümlük dilimden 5 bölüm; -All bütün bölümler (mağaza derlemesi öncesi); -Seed N aynı örneklemi tekrarlar.
if ($All) { $env:KATKAT_PLAY_ALL = "1" } else { Remove-Item Env:KATKAT_PLAY_ALL -ErrorAction SilentlyContinue }
if ($Seed -gt 0) { $env:KATKAT_PLAY_SEED = [string]$Seed } else { Remove-Item Env:KATKAT_PLAY_SEED -ErrorAction SilentlyContinue }

$ErrorActionPreference = 'Stop'
$Unity = if ($env:KATKAT_UNITY) { $env:KATKAT_UNITY } else { 'C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe' }
$Root = Split-Path -Parent $PSScriptRoot
$Out = Join-Path $Root 'Logs\batch'
New-Item -ItemType Directory -Force $Out | Out-Null

function Invoke-Unity([string[]]$UnityArgs, [string]$Name, [switch]$Visible) {
    $log = Join-Path $Out "$Name.log"
    $all = @(if ($Visible) { @() } else { @('-batchmode') }) + @('-projectPath', "`"$Root`"", '-logFile', "`"$log`"") + $UnityArgs
    Write-Host "Unity $($all -join ' ')"
    $p = Start-Process -FilePath $Unity -ArgumentList $all -Wait -PassThru -NoNewWindow
    Write-Host "[$Name] çıkış kodu: $($p.ExitCode)  günlük: $log"
    return $p.ExitCode
}

switch ($Command) {
    'setup'           { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.ProjectSetup.RunAll') 'setup' }
    'test-edit'       { $c = Invoke-Unity @('-runTests', '-testPlatform', 'EditMode', '-testResults', "`"$Out\editmode-results.xml`"") 'test-edit' }
    'test-play-visible' {
        # Pencereli editör: Game penceresinde bölümler oynanırken izlenir; bitince Unity kapanır.
        $env:KATKAT_TEST_SPEED = [string]$Speed
        $extra = if ($Filter) { @('-testFilter', $Filter) } else { @() }
        $c = Invoke-Unity (@('-runTests', '-testPlatform', 'PlayMode', '-testResults', "`"$Out\playmode-visible-results.xml`"") + $extra) 'test-play-visible' -Visible
    }
    'test-play'       {
        $extra = if ($Filter) { @('-testFilter', $Filter) } else { @() }
        $c = Invoke-Unity (@('-runTests', '-testPlatform', 'PlayMode', '-testResults', "`"$Out\playmode-results.xml`"") + $extra) 'test-play'
    }
    'validate-levels' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.LevelValidationMenu.RunBatch') 'validate-levels' }
    'capture'         { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.PeelCapture.CaptureAll') 'capture' }
    'capture-v3'      { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CaptureVisualV3') 'capture-v3' }
    'capture-v5'      { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CaptureV5') 'capture-v5' }
    'capture-usage'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CaptureUsage') 'capture-usage' }
    'capture-size'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CaptureBoardSize') 'capture-size' }
    'capture-tablet-map' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CaptureTabletMapBatch') 'capture-tablet-map' }
    'capture-vr2'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureVr2.RunBatch') 'capture-vr2' }
    'capture-bucket' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureBucket.RunBatch') 'capture-bucket' } # 2026-11-23 kova kipi
    'capture-globe'  { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureGlobe.RunBatch') 'capture-globe' } # 2026-11-28 küre harita
    'capture-water'  { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureWater.RunBatch') 'capture-water' } # 2026-11-25 su kipi
    'capture-kap'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureContainerAudit.RunBatch') 'capture-kap' } # 2026-11-26 kova/torba yerleşim denetimi
    'audit-kap'      { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.ContainerAudit.RunBatch') 'audit-kap' } # 2026-11-26 kova/torba tüm bölüm denetimi
    'capture-v14' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV14.RunBatch') 'capture-v14' }
    'capture-bgtrial' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureBgTrial.RunBatch') 'capture-bgtrial' }
    'vine-art'        { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.VineArt.RunBatch') 'vine-art' }
    'capture-trayart' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureTrayArt.RunBatch') 'capture-trayart' }
    'capture-flight' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureFlight.RunBatch') 'capture-flight' } # 2026-11-27 dalgalı uçuş
    'capture-loading' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureLoading.RunBatch') 'capture-loading' } # 2026-11-28 açılış ve zarf yükleme
    'capture-tray'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CaptureTray') 'capture-tray' }
    'capture-mascot'  { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CaptureMascot') 'capture-mascot' }
    'live-capture'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.LiveMatchTools.CaptureBatch') 'live-capture' }
    'live-report'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.LiveMatchTools.RunBatch') 'live-report' }
    'loc-check'       { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.LocCheck.RunBatch') 'loc-check' }
    'capture-v9-before' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV9.Before') 'capture-v9-before' }
    'capture-v9-after'  { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV9.After') 'capture-v9-after' }
    'capture-daily-tier' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV9.DailyTier') 'capture-daily-tier' }
    'capture-collection' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV9.CollectionGrid') 'capture-collection' }
    'capture-shell-before' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV10Shell.Before') 'capture-shell-before' }
    'capture-shell-after' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV10Shell.After') 'capture-shell-after' }
    'capture-showcase' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV10Shell.Showcase') 'capture-showcase' }
    'stone-materials' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.StoneModelTools.BuildMaterials') 'stone-materials' }
    'texture-budget' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TextureBudget.ApplyBatch') 'texture-budget' } # 2026-11-23 ölçülmüş doku bütçesi
    'stone-bounds' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.StoneModelTools.ReportBounds') 'stone-bounds' }
    'capture-game-before' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV10Game.Before') 'capture-game-before' }
    'capture-game-after' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV10Game.After') 'capture-game-after' }
    'capture-update'  { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureUpdate.Run') 'capture-update' }
    'capture-early'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureEarlyHelp.RunBatch') 'capture-early' } # 2026-11-30 bedava hamle, sandık, otomatik ipucu
    'capture-v11'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV11.Run') 'capture-v11' }
    'capture-v12'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV12.Run') 'capture-v12' }
    'capture-v13-pages' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV13Pages.Run') 'capture-v13-pages' }
    'capture-ui1'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV13Pages.RunUi1') 'capture-ui1' }
    'capture-ui2'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV13Pages.RunUi2') 'capture-ui2' }
    'capture-vr1'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV13Pages.RunVr1') 'capture-vr1' }
    'capture-vr1-p1'  { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV13Pages.RunVr1P1') 'capture-vr1-p1' }
    'capture-ui3'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV13Pages.RunUi3') 'capture-ui3' }
    'capture-store'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureStore.Run') 'capture-store' }
    'usage-ui3'       { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV13Pages.UsageUi3') 'usage-ui3' }
    'trailer-frames'  { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TrailerCapture.Run') 'trailer-frames' }
    'trailer-punch'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TrailerCapture.RunPunch') 'trailer-punch' }
    'trailer-ad'      { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TrailerCapture.RunAd') 'trailer-ad' } # Meta reklamı (2026-11-19), kurgu tools/trailer-ad.ps1
    'trailer-promo'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TrailerCapture.RunPromo2') 'trailer-promo' } # reklam v2 (2026-11-28), kurgu tools/trailer-promo.ps1
    'anim-demo'       { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TrailerCapture.RunAnimDemo') 'anim-demo' } # taş akışı izleme videosu (2026-11-19), kurgu tools/anim-demo.ps1
    'map-demo'        { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TrailerCapture.RunMapDemo') 'map-demo' } # yolculuk haritası hareketi videosu (2026-11-19), kurgu tools/map-demo.ps1
    'shop-shots'      { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TrailerCapture.RunShopShots') 'shop-shots' } # mağaza ekran görüntüleri (2026-11-20) → Logs/shop_shots
    'booster-demo'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.TrailerCapture.RunBoosterDemo') 'booster-demo' } # güçlendirici efektleri videosu (2026-11-20) → Logs/booster_demo
    'capture-v7'      { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureV7.Run') 'capture-v7' }
    'export-art'      { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.ArtExport.ExportAll') 'export-art' }
    'capture-game'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CaptureAll') 'capture-game' }
    'capture-pop'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.GameCapture.CapturePop') 'capture-pop' } # taş akışı ara kareleri (2026-11-19)
    'stack-levels'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.StackShapeLevels.RunBatch') 'stack-levels' } # 2026-12-03 katmanlı yapı test bölümleri → Resources/Test
    'stone-render'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.StoneRender3D.RunBatch') 'stone-render' } # 2026-12-04 3D taş modellerinden katman görselleri → Resources/Stones3D
    'board3d-measure' { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.Board3DBuild.MeasureBatch') 'board3d-measure' } # 2026-12-04 3D taş/tepsi model ölçümü → Logs/board3d_models.md
    'board3d-build'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.Board3DBuild.BuildBatch') 'board3d-build' } # 2026-12-04 3D taş/tepsi prefabları → Resources/Board3D
    'board3d-smart'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.Board3DSmart.MeasureBatch') 'board3d-smart' } # 2026-12-04 smart mesh taş/tepsi ölçüm ve önizleme → Logs/board3d_smart.md
    'board3d-levels'  { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.StackShapeLevels.RunBatch3D') 'board3d-levels' } # 2026-12-04 3D tahta test bölümleri → Resources/Test3D
    'board3d-lab'     { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.Board3DLab.RunBatch') 'board3d-lab' } # 2026-12-04 3D görsel test sahnesi (4 test, KATKAT_LAB_ELEV açı taraması) → Logs/captures/lab
    'board3d-proto'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.Board3DCapture.RunBatch') 'board3d-proto' } # 2026-12-04 3D tahta prototipi: sahne + doğrulama + yakalama → Logs/captures/board3d
    'capture-stack'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.CaptureStack.RunBatch') 'capture-stack' } # 2026-12-03 katmanlı yapı yakalamaları
    'catalog-bags'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.LabLevels.BuildCatalogBags') 'catalog-bags' } # 2026-11-24 15'ten 8'de bir torba bölümü → Resources/Levels
    'catalog-water'   { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.LabLevels.BuildCatalogWater') 'catalog-water' } # 2026-11-26 19'dan 8'de bir su (kova) bölümü
    'early-trials'    { $c = Invoke-Unity @('-quit', '-executeMethod', 'KatKat.EditorTools.LabLevels.BuildEarlyTrials') 'early-trials' } # 2026-12-01 2. bölüm su, 5. bölüm torba (kolay)
    'build-android'   { $c = Invoke-Unity @('-quit', '-buildTarget', 'Android', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildAndroid') 'build-android' }
    'build-android-acik' { $c = Invoke-Unity @('-quit', '-buildTarget', 'Android', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildAndroidUnlockAll') 'build-android-acik' }
    'build-android-notifytest' { $c = Invoke-Unity @('-quit', '-buildTarget', 'Android', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildAndroidNotifyTest') 'build-android-notifytest' }
    'build-android-vr1' { $c = Invoke-Unity @('-quit', '-buildTarget', 'Android', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildAndroidVr1') 'build-android-vr1' }
    'build-android-appgallery' { $c = Invoke-Unity @('-quit', '-buildTarget', 'Android', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildAndroidAppGallery') 'build-android-appgallery' }
    'build-android-store' { $c = Invoke-Unity @('-quit', '-buildTarget', 'Android', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildAndroidStore') 'build-android-store' }
    'build-android-store-test' { $c = Invoke-Unity @('-quit', '-buildTarget', 'Android', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildAndroidStoreTestAds') 'build-android-store-test' }
    'build-ios'       { $c = Invoke-Unity @('-quit', '-buildTarget', 'iOS', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildIOS') 'build-ios' }
    'build-windows'   { $c = Invoke-Unity @('-quit', '-buildTarget', 'Win64', '-executeMethod', 'KatKat.EditorTools.BuildScripts.BuildWindows') 'build-windows' }
    default { throw "Bilinmeyen komut: $Command" }
}
exit $c

