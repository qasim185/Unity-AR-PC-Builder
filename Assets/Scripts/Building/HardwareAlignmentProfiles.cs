using UnityEngine;

namespace Building
{
    public struct MotherboardSlotProfile
    {
        public Vector3 cpuLocalToMoboSlot;
        public Vector3 ramLocalToMoboSlot;
        public Vector3 nvmeLocalToMoboSlot;
    }

    public struct CasingLayoutProfile
    {
        public bool rotate180;
        public bool hasPsuShroud;
        public Vector3 moboSlotWorldPos;
        public Vector3 psuSlotWorldPos;
        public Vector3 sataSlotWorldPos;
        public Vector3 rearFanWorldPos;
        public Vector3 frontFan1WorldPos;
        public Vector3 frontFan2WorldPos;
    }

    /// <summary>
    /// Central calibrated alignment database for:
    /// - All 5 RAM stick orientations & seating offsets (gold pins always into -X DIMM slot, heatspreader/RGB facing +X).
    /// - All 7 Motherboard sub-slot layouts (CPU, Cooler, RAM DIMM A2, M.2 NVMe relative to MotherboardMountPoint).
    /// - All 10 PC Casing interior layouts (orientation, motherboard tray, GPU, PSU, SATA caddy, rear & front fans).
    /// </summary>
    public static class HardwareAlignmentProfiles
    {
        // GPU slot anchor offset locked to MotherboardMountPoint so GPU PCIe fingers always align with PCIe x16
        public static readonly Vector3 GpuOffsetFromMoboSlot = new Vector3(0.0740f, -0.0170f, 0.0800f);

        // Cooler mount sits 3.5mm in +X from CPU socket center (flush against CPU IHS surface)
        public static readonly Vector3 CoolerOffsetFromCpuSlot = new Vector3(0.0035f, 0f, 0f);

        /// <summary>
        /// Calibrates PartTransformOffset for each RAM stick from Rams.glb so gold pins point -X into the DIMM slot
        /// and heatspreader/RGB top faces +X outward toward the glass panel.
        /// </summary>
        public static void ApplyRamCalibration(string partName, PartTransformOffset offset)
        {
            if (offset == null) return;
            string l = (partName ?? "").ToLowerInvariant();

            // Visually verified across all 5 models in Rams.glb:
            // - Crucial Ballistix DDR4 & GradienT RGB DDR4: gold pins on -X, top on +X -> rotation (0, 0, 0)
            // - Kingston HyperX FURY DDR4, Standard DDR4, and DDR4 (Performance): gold pins on +X, top on -X -> rotation (0, 180, 0)
            bool pinsOnPositiveX = !(l.Contains("crucial") || l.Contains("ballistix") || l.Contains("gradient"));

            offset.rotationOffset = pinsOnPositiveX ? new Vector3(0f, 180f, 0f) : Vector3.zero;
            // Slim Standard DDR4 is 34.2mm deep vs ~44mm heatspreader sticks; inset 4mm into DIMM slot so pins seat cleanly
            offset.positionOffset = l.Contains("standard") ? new Vector3(-0.0045f, 0f, 0f) : Vector3.zero;
            offset.scaleMultiplier = Vector3.one;
        }

        /// <summary>
        /// Returns calibrated CPU, RAM (DIMM Slot A2), and M.2 NVMe positions relative to MotherboardMountPoint
        /// for each of the 7 supported motherboards.
        /// </summary>
        public static MotherboardSlotProfile GetMotherboardProfile(string motherboardName)
        {
            string l = (motherboardName ?? "").ToLowerInvariant();

            if (l.Contains("b550"))
            {
                return new MotherboardSlotProfile
                {
                    cpuLocalToMoboSlot = new Vector3(0.0055f, 0.1174f, 0.0582f),
                    ramLocalToMoboSlot = new Vector3(0.0200f, 0.1154f, 0.1417f),
                    nvmeLocalToMoboSlot = new Vector3(0.0080f, 0.0274f, 0.0392f)
                };
            }
            if (l.Contains("x570"))
            {
                return new MotherboardSlotProfile
                {
                    cpuLocalToMoboSlot = new Vector3(0.0065f, 0.1124f, 0.0682f),
                    ramLocalToMoboSlot = new Vector3(0.0210f, 0.1094f, 0.1517f),
                    nvmeLocalToMoboSlot = new Vector3(0.0085f, 0.0274f, 0.0412f)
                };
            }
            if (l.Contains("z490-e") || l.Contains("z490e"))
            {
                return new MotherboardSlotProfile
                {
                    cpuLocalToMoboSlot = new Vector3(0.0065f, 0.1024f, 0.0462f),
                    ramLocalToMoboSlot = new Vector3(0.0200f, 0.1094f, 0.1132f),
                    nvmeLocalToMoboSlot = new Vector3(0.0080f, 0.0244f, 0.0342f)
                };
            }
            if (l.Contains("maximus"))
            {
                return new MotherboardSlotProfile
                {
                    cpuLocalToMoboSlot = new Vector3(0.0065f, 0.1034f, 0.0602f),
                    ramLocalToMoboSlot = new Vector3(0.0210f, 0.1124f, 0.1372f),
                    nvmeLocalToMoboSlot = new Vector3(0.0085f, 0.0274f, 0.0422f)
                };
            }
            if (l.Contains("b660m"))
            {
                return new MotherboardSlotProfile
                {
                    cpuLocalToMoboSlot = new Vector3(0.0075f, 0.0884f, 0.0582f),
                    ramLocalToMoboSlot = new Vector3(0.0220f, 0.1004f, 0.1402f),
                    nvmeLocalToMoboSlot = new Vector3(0.0090f, 0.0224f, 0.0392f)
                };
            }
            if (l.Contains("nzxt") || l.Contains("n7"))
            {
                return new MotherboardSlotProfile
                {
                    cpuLocalToMoboSlot = new Vector3(0.0065f, 0.1054f, 0.0602f),
                    ramLocalToMoboSlot = new Vector3(0.0205f, 0.1104f, 0.1467f),
                    nvmeLocalToMoboSlot = new Vector3(0.0085f, 0.0274f, 0.0392f)
                };
            }

            // Default: MSI B450 TOMAHAWK MAX canonical ATX layout (DIMM Slot A2)
            return new MotherboardSlotProfile
            {
                cpuLocalToMoboSlot = new Vector3(0.0055f, 0.1174f, 0.0462f),
                ramLocalToMoboSlot = new Vector3(0.0200f, 0.1204f, 0.1337f),
                nvmeLocalToMoboSlot = new Vector3(0.0080f, 0.0274f, 0.0392f)
            };
        }

        /// <summary>
        /// Returns calibrated orientation and world slot anchors for each of the 10 PC Casings
        /// once aligned to the workbench desk surface (center X = -0.010, min Y = 0.425, center Z = 0).
        /// </summary>
        public static CasingLayoutProfile GetCasingProfile(string casingName)
        {
            string clean = (casingName ?? "").Replace("(Active)", "").Trim().ToLowerInvariant();

            if (clean == "casing 10" || clean.Contains("casing 10"))
            {
                return new CasingLayoutProfile
                {
                    rotate180 = false,
                    hasPsuShroud = true,
                    moboSlotWorldPos = new Vector3(-0.0950f, 0.7320f, -0.1440f),
                    psuSlotWorldPos = new Vector3(-0.0100f, 0.5080f, -0.1840f),
                    sataSlotWorldPos = new Vector3(-0.0100f, 0.5050f, 0.1400f),
                    rearFanWorldPos = new Vector3(0.0220f, 0.8580f, -0.2420f),
                    frontFan1WorldPos = new Vector3(-0.0100f, 0.8620f, 0.1940f),
                    frontFan2WorldPos = new Vector3(-0.0100f, 0.7270f, 0.1940f)
                };
            }
            if (clean == "casing 1" || clean.Contains("casing 1"))
            {
                return new CasingLayoutProfile
                {
                    rotate180 = false,
                    hasPsuShroud = false,
                    moboSlotWorldPos = new Vector3(-0.0740f, 0.7350f, -0.1710f),
                    psuSlotWorldPos = new Vector3(-0.0100f, 0.5050f, -0.2080f),
                    sataSlotWorldPos = new Vector3(-0.0100f, 0.4850f, 0.1600f),
                    rearFanWorldPos = new Vector3(0.0240f, 0.8620f, -0.2680f),
                    frontFan1WorldPos = new Vector3(-0.0050f, 0.8550f, 0.2580f),
                    frontFan2WorldPos = new Vector3(-0.0050f, 0.7200f, 0.2580f)
                };
            }
            if (clean == "casing 2" || clean.Contains("casing 2"))
            {
                return new CasingLayoutProfile
                {
                    rotate180 = false,
                    hasPsuShroud = true,
                    moboSlotWorldPos = new Vector3(-0.0950f, 0.7080f, -0.1300f),
                    psuSlotWorldPos = new Vector3(-0.0120f, 0.5050f, -0.1680f),
                    sataSlotWorldPos = new Vector3(-0.0120f, 0.5000f, 0.1300f),
                    rearFanWorldPos = new Vector3(0.0180f, 0.8350f, -0.2280f),
                    frontFan1WorldPos = new Vector3(-0.0120f, 0.8400f, 0.1840f),
                    frontFan2WorldPos = new Vector3(-0.0120f, 0.7050f, 0.1840f)
                };
            }
            if (clean == "casing 6" || clean.Contains("casing 6"))
            {
                return new CasingLayoutProfile
                {
                    rotate180 = false,
                    hasPsuShroud = true,
                    moboSlotWorldPos = new Vector3(-0.0820f, 0.7260f, -0.1160f),
                    psuSlotWorldPos = new Vector3(-0.0100f, 0.5050f, -0.1540f),
                    sataSlotWorldPos = new Vector3(-0.0100f, 0.5000f, 0.1150f),
                    rearFanWorldPos = new Vector3(0.0280f, 0.8500f, -0.2140f),
                    frontFan1WorldPos = new Vector3(-0.0100f, 0.8550f, 0.2120f),
                    frontFan2WorldPos = new Vector3(-0.0100f, 0.7200f, 0.2120f)
                };
            }
            if (clean == "casing 9" || clean.Contains("casing 9"))
            {
                return new CasingLayoutProfile
                {
                    rotate180 = true,
                    hasPsuShroud = true,
                    moboSlotWorldPos = new Vector3(-0.0880f, 0.7350f, -0.1180f),
                    psuSlotWorldPos = new Vector3(-0.0100f, 0.5080f, -0.1580f),
                    sataSlotWorldPos = new Vector3(-0.0100f, 0.5050f, 0.1200f),
                    rearFanWorldPos = new Vector3(0.0260f, 0.8600f, -0.2160f),
                    frontFan1WorldPos = new Vector3(-0.0100f, 0.8650f, 0.2160f),
                    frontFan2WorldPos = new Vector3(-0.0100f, 0.7300f, 0.2160f)
                };
            }

            // Default: Casing 5
            return new CasingLayoutProfile
            {
                rotate180 = false,
                hasPsuShroud = true,
                moboSlotWorldPos = new Vector3(-0.0840f, 0.7200f, -0.1300f),
                psuSlotWorldPos = new Vector3(-0.0100f, 0.5110f, -0.1680f),
                sataSlotWorldPos = new Vector3(-0.0100f, 0.5050f, 0.1300f),
                rearFanWorldPos = new Vector3(0.0300f, 0.8470f, -0.2280f),
                frontFan1WorldPos = new Vector3(-0.0100f, 0.8550f, 0.2260f),
                frontFan2WorldPos = new Vector3(-0.0100f, 0.7200f, 0.2260f)
            };
        }
    }
}
