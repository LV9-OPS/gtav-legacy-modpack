# Phase 6: apply optimized GTA V Legacy graphics settings (RX 9070 XT 16 GB / 9800X3D / 32 GB).
# Run only while GTA is closed (the game rewrites settings.xml on exit). Backs up first.
$ErrorActionPreference = 'Stop'
if (Get-Process GTA5, PlayGTAV -ErrorAction SilentlyContinue) { throw 'GTA is running: close it first' }
$s  = "$env:USERPROFILE\Documents\Rockstar Games\GTA V\settings.xml"
$bk = "F:\IA\GTA V MODDING\Backups\Legacy_settings.xml.before_phase6_$(Get-Date -Format yyyyMMdd_HHmmss)"
Copy-Item $s $bk
$set = [ordered]@{
  'Tessellation'          = '3'         # very high, cheap on RDNA4
  'LodScale'              = '1.000000'  # distance scaling max (X3D CPU handles it)
  'ShadowQuality'         = '3'         # very high
  'ReflectionQuality'     = '3'         # ultra
  'ReflectionMSAA'        = '2'
  'MSAA'                  = '2'         # was 8: far too heavy at 4K; 2x + NVE sharpening
  'FXAA_Enabled'          = 'false'     # avoids blur on top of MSAA
  'WaterQuality'          = '2'         # very high
  'GrassQuality'          = '2'         # very high (ultra = big CPU/GPU cost)
  'Shadow_SoftShadows'    = '4'         # AMD CHS (contact hardening)
  'UltraShadows_Enabled'  = 'true'      # high-resolution shadows
  'Shadow_LongShadows'    = 'true'
  'CityDensity'           = '1.000000'
  'PedVarietyMultiplier'  = '0.800000'  # 1.0 -> 0.8 on 29/11: frees streaming memory for map textures
  'VehicleVarietyMultiplier' = '0.600000'  # 1.0 -> 0.6 on 29/11: heavy add-on models kept resident starved map textures (blurry hedges/ground); variety comes from maxNum 3 caps
  'HdStreamingInFlight'   = 'true'      # SSD
  'MaxLodScale'           = '1.000000'  # 0.7 on 29/11 (1.0 + Extra Vegetation overloaded streaming); 1.0 again 02/12 with Resource Adjuster (bigger streaming budget)
  'Windowed'              = '2'         # borderless at native resolution
  # NVE requirements (the game reset them to auto values on 27/11 20:38, configSource SMC_AUTO)
  'TextureQuality'        = '2'         # very high: only level with full-res textures (High drops the top mip). Starved at 7.6 GB budget on 29/11; OK with Resource Adjuster budget 12.6 GB (additionalGPUMemory 11000)
  'AnisotropicFiltering'  = '16'        # 8 -> 16 on 29/11: sharper ground/driveways at grazing angles
  'ShaderQuality'         = '2'         # very high: required by NVE
  'PostFX'                = '3'         # ultra: NVE needs very high or ultra
  'ParticleQuality'       = '2'         # very high: NVE needs very high or ultra
  'SSAO'                  = '2'
}
$c = [IO.File]::ReadAllText($s)
foreach ($k in $set.Keys) {
  $pattern = "<$k value=`"[^`"]*`" />"
  if ($c -notmatch $pattern) { throw "missing key $k" }
  $c = [regex]::Replace($c, $pattern, "<$k value=`"$($set[$k])`" />")
}
$c = $c -replace '<configSource>SMC_(AUTO|UNKNOWN)</configSource>', '<configSource>SMC_USER</configSource>'   # the game also resets to SMC_UNKNOWN (02/12 14:00)
[IO.File]::WriteAllText($s, $c, (New-Object Text.UTF8Encoding($false)))
[xml]$null = $c
"backup: $bk"
$set.Keys | ForEach-Object { ([regex]::Match($c, "<$_ value=`"[^`"]*`" />")).Value }
