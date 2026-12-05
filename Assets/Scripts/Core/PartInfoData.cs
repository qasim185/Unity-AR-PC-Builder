using System;
using System.Collections.Generic;
using UnityEngine;

namespace Core
{
    [System.Serializable]
    public class PartInfoData
    {
        public string partName;
        public PCPartCategory category;
        public string socketType;
        public int powerConsumptionWatts;
        [TextArea(3, 8)]
        public string educationalDescription;
        public string[] compatibleWithList;

        public PartInfoData()
        {
            compatibleWithList = Array.Empty<string>();
        }

        public PartInfoData(
            string partName,
            PCPartCategory category,
            string socketType,
            int powerConsumptionWatts,
            string educationalDescription,
            string[] compatibleWithList)
        {
            this.partName = partName;
            this.category = category;
            this.socketType = socketType;
            this.powerConsumptionWatts = powerConsumptionWatts;
            this.educationalDescription = educationalDescription;
            this.compatibleWithList = compatibleWithList ?? Array.Empty<string>();
        }

        /// <summary>
        /// Retrieves the comprehensive educational guide and compatibility dataset for a specified part name.
        /// </summary>
        public static PartInfoData GetInfoForPart(string name, PCPartCategory fallbackCategory = PCPartCategory.CPU)
        {
            if (string.IsNullOrEmpty(name))
            {
                return GetDefaultInfo(fallbackCategory);
            }

            string clean = name.Trim();
            foreach (var kvp in EducationDatabase)
            {
                if (clean.IndexOf(kvp.Key, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    kvp.Key.IndexOf(clean, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return kvp.Value;
                }
            }

            return GetDefaultInfo(fallbackCategory, clean);
        }

        private static PartInfoData GetDefaultInfo(PCPartCategory cat, string fallbackName = null)
        {
            string displayName = fallbackName ?? (cat == PCPartCategory.CPU ? "Processor" : cat.ToString());
            return cat switch
            {
                PCPartCategory.CPU => new PartInfoData(
                    displayName,
                    PCPartCategory.CPU,
                    "AM4 / LGA",
                    65,
                    "The Central Processing Unit (CPU) is the primary engine of the computer that interprets and executes system instructions. It connects into a specific motherboard socket matching its pin grid design.",
                    new[] { "Matching Socket Motherboard", "Compatible CPU Cooler", "DDR4/DDR5 Memory" }),

                PCPartCategory.Motherboard => new PartInfoData(
                    displayName,
                    PCPartCategory.Motherboard,
                    "ATX Socket Hub",
                    50,
                    "The Motherboard (Mainboard) acts as the central backbone of the computer, routing communication and power between CPU, Memory, GPU, and Storage devices.",
                    new[] { "Matching CPU Socket", "PCIe GPUs", "DDR4 / DDR5 RAM", "Standard ATX Chassis" }),

                PCPartCategory.GPU => new PartInfoData(
                    displayName,
                    PCPartCategory.GPU,
                    "PCIe x16",
                    220,
                    "The Graphics Processing Unit (GPU) computes specialized 3D visuals, rendering pipelines, and parallel computations. It mounts into a PCIe x16 motherboard slot and requires high wattage from the PSU.",
                    new[] { "PCIe x16 Slot", "650W+ Power Supply", "Sufficient Case Clearance" }),

                PCPartCategory.RAM => new PartInfoData(
                    displayName,
                    PCPartCategory.RAM,
                    "DDR4 / DDR5 DIMM",
                    15,
                    "Random Access Memory (RAM) provides ultrafast volatile workspace storage for running operating system tasks and games. Must match the DDR generation supported by the motherboard.",
                    new[] { "Compatible Motherboard RAM Slots", "Dual-Channel Configurations" }),

                PCPartCategory.Storage => new PartInfoData(
                    displayName,
                    PCPartCategory.Storage,
                    "M.2 NVMe / SATA III",
                    8,
                    "Non-volatile storage maintains the operating system, applications, and files permanently. NVMe drives mount directly into motherboard M.2 slots using PCIe lanes for maximum speed.",
                    new[] { "Motherboard M.2 NVMe Slot", "SATA III Ports & Cables" }),

                PCPartCategory.PSU => new PartInfoData(
                    displayName,
                    PCPartCategory.PSU,
                    "ATX 12V Power Rails",
                    650,
                    "The Power Supply Unit (PSU) transforms AC wall voltage into clean, regulated DC voltage rails (12V, 5V, 3.3V) for all computer components.",
                    new[] { "Standard ATX Casing Mount", "EPS 8-pin CPU Connector", "PCIe 8-pin GPU Connectors" }),

                PCPartCategory.Cooler => new PartInfoData(
                    displayName,
                    PCPartCategory.Cooler,
                    "Socket Bracket",
                    15,
                    "CPU Coolers disperse intense heat concentrated on the silicon heat spreader via copper heatpipes, aluminum fin stacks, or liquid radiators with fans.",
                    new[] { "Matching CPU Socket Mounts", "Sufficient Case Radiator/Height Space" }),

                _ => new PartInfoData(
                    displayName,
                    cat,
                    "Chassis Interface",
                    0,
                    "Hardware enclosure providing airflow channels, structural anchoring, and grounding shielding for all internal computing components.",
                    new[] { "ATX / Micro-ATX Motherboards", "Standard PSU Mounts" })
            };
        }

        public static readonly Dictionary<string, PartInfoData> EducationDatabase = new Dictionary<string, PartInfoData>(StringComparer.OrdinalIgnoreCase)
        {
            // === CPUS ===
            {
                "AMD Ryzen 5 5600X",
                new PartInfoData(
                    "AMD Ryzen 5 5600X",
                    PCPartCategory.CPU,
                    "AMD AM4 (PGA 1331)",
                    65,
                    "The AMD Ryzen 5 5600X features 6 cores and 12 threads built on the 7nm Zen 3 architecture. It uses the AM4 Pin Grid Array (PGA 1331) socket where pins reside on the processor itself. Requires an AM4 motherboard with updated BIOS.",
                    new[] { "MSI B450 TOMAHAWK MAX", "ASUS ROG STRIX B550-A GAMING", "ASUS ROG STRIX X570-E GAMING", "AM4 Compatible Coolers", "DDR4 Memory" })
            },
            {
                "AMD Ryzen 5 7600",
                new PartInfoData(
                    "AMD Ryzen 5 7600",
                    PCPartCategory.CPU,
                    "AMD AM5 (LGA 1718)",
                    65,
                    "Built on AMD's Zen 4 architecture with TSMC 5nm process, the Ryzen 5 7600 transitions to a Land Grid Array (LGA 1718) socket where pins reside on the motherboard. Exclusively supports high-speed DDR5 memory.",
                    new[] { "AMD AM5 Motherboards (B650 / X670)", "DDR5 Memory Only", "AM5/AM4 Compatible Coolers" })
            },
            {
                "AMD Ryzen 7000 Series",
                new PartInfoData(
                    "AMD Ryzen 7000 Series",
                    PCPartCategory.CPU,
                    "AMD AM5 (LGA 1718)",
                    105,
                    "High-performance Zen 4 processor offering unlocked multiplier clock speeds and PCIe 5.0 lanes. Requires robust VRM cooling on modern AM5 chipsets and DDR5 RAM.",
                    new[] { "AMD AM5 Motherboards", "DDR5 High-Frequency RAM", "240mm+ Liquid or Tower Cooler" })
            },
            {
                "Intel 9th Gen Core i9",
                new PartInfoData(
                    "Intel 9th Gen Core i9",
                    PCPartCategory.CPU,
                    "Intel LGA 1151 (Socket H4)",
                    95,
                    "The Intel 9th Gen Core i9 is an 8-core, 16-thread unlocked processor using Intel's Land Grid Array (LGA 1151 revision 2). It requires 300-series chipsets (e.g. Z390, Z370) with DDR4 memory.",
                    new[] { "ASUS ROG MAXIMUS IX FORMULA (LGA 1151)", "Intel Z390 / Z370 Motherboards", "DDR4 Dual-Channel RAM" })
            },
            {
                "Intel Core i5-661",
                new PartInfoData(
                    "Intel Core i5-661",
                    PCPartCategory.CPU,
                    "Intel LGA 1156 (Socket H)",
                    87,
                    "A classic dual-core Intel processor with integrated HD Graphics and Clarkdale 32nm die. Uses LGA 1156 socket and DDR3 memory support.",
                    new[] { "Intel H55 / P55 Motherboards", "DDR3 Memory" })
            },
            {
                "Intel Celeron G1610",
                new PartInfoData(
                    "Intel Celeron G1610",
                    PCPartCategory.CPU,
                    "Intel LGA 1155 (Socket H2)",
                    55,
                    "An entry-level 2-core Ivy Bridge processor utilizing the LGA 1155 socket. Ideal for basic office computing with ultra-low thermal dissipation (55W TDP).",
                    new[] { "Intel B75 / H61 / Z77 Motherboards", "DDR3 Memory" })
            },

            // === MOTHERBOARDS ===
            {
                "MSI B450 TOMAHAWK MAX",
                new PartInfoData(
                    "MSI B450 TOMAHAWK MAX",
                    PCPartCategory.Motherboard,
                    "AMD Socket AM4",
                    50,
                    "One of the most popular ATX AM4 motherboards featuring heavy plated heatsinks and Core Boost technology. Supports Ryzen 1000 through 5000 series with 4 DDR4 slots and Turbo M.2 NVMe slot.",
                    new[] { "AMD Ryzen 5 5600X", "All AMD AM4 Processors", "DDR4 RAM (up to 4133MHz OC)", "PCIe GPUs (RTX 3080, RX 580)" })
            },
            {
                "ASUS ROG STRIX B550-A",
                new PartInfoData(
                    "ASUS ROG STRIX B550-A GAMING",
                    PCPartCategory.Motherboard,
                    "AMD Socket AM4",
                    55,
                    "A premium white/silver gaming ATX motherboard offering PCIe 4.0 connectivity, robust power stages (12+2), and dual M.2 slots with built-in thermal guards for high-speed SSDs.",
                    new[] { "AMD Ryzen 5 5600X", "AMD Zen 3 Processors", "PCIe 4.0 Graphics Cards", "DDR4 Memory" })
            },
            {
                "ASUS ROG STRIX X570-E",
                new PartInfoData(
                    "ASUS ROG STRIX X570-E GAMING",
                    PCPartCategory.Motherboard,
                    "AMD Socket AM4",
                    65,
                    "Enthusiast-grade X570 motherboard providing full PCIe 4.0 lanes across both GPU and storage slots, active chipset cooling fan, and Aura Sync RGB headers.",
                    new[] { "AMD Ryzen 5 5600X", "AMD Ryzen 3000/5000 CPUs", "Gen4 NVMe SSDs", "High-End PCIe GPUs" })
            },
            {
                "ASUS ROG STRIX Z490-E",
                new PartInfoData(
                    "ASUS ROG STRIX Z490-E GAMING",
                    PCPartCategory.Motherboard,
                    "Intel LGA 1200",
                    60,
                    "Engineered for 10th and 11th Gen Intel Core processors with LGA 1200 socket. Features AI Overclocking, robust VRM heatpipes, and dual M.2 heatsinks.",
                    new[] { "Intel 10th & 11th Gen Core CPUs", "DDR4 RAM (up to 4600MHz)", "PCIe x16 GPUs" })
            },
            {
                "ASUS ROG MAXIMUS IX FORMULA",
                new PartInfoData(
                    "ASUS ROG MAXIMUS IX FORMULA",
                    PCPartCategory.Motherboard,
                    "Intel LGA 1151",
                    60,
                    "Flagship Republic of Gamers motherboard with integrated CrossChill EK II hybrid water-cooling block over the VRMs, ROG Armor shielding, and dual M.2 slots.",
                    new[] { "Intel 9th Gen Core i9", "Intel 6th/7th/8th/9th Gen LGA 1151 CPUs", "DDR4 RAM", "PCIe 3.0/4.0 GPUs" })
            },
            {
                "ASUS TUF GAMING B660M-PLUS",
                new PartInfoData(
                    "ASUS TUF GAMING B660M-PLUS WIFI D4",
                    PCPartCategory.Motherboard,
                    "Intel LGA 1700",
                    55,
                    "Compact Micro-ATX gaming board supporting 12th, 13th, and 14th Gen Intel Core processors on LGA 1700. Features military-grade TUF chokes, PCIe 5.0 readiness, and DDR4 support.",
                    new[] { "Intel 12th/13th/14th Gen LGA 1700 CPUs", "DDR4 Memory", "PCIe GPUs" })
            },
            {
                "NZXT N7 Z490",
                new PartInfoData(
                    "NZXT N7 Z490",
                    PCPartCategory.Motherboard,
                    "Intel LGA 1200",
                    50,
                    "Sleek clean matte metal armor covering the entire PCB, tailored for modern minimalist PC builds. Fully compatible with NZXT CAM software for fan and RGB lighting control.",
                    new[] { "Intel 10th/11th Gen LGA 1200 CPUs", "DDR4 RAM", "PCIe Graphics Cards" })
            },

            // === GPUS ===
            {
                "GeForce RTX 3080",
                new PartInfoData(
                    "GeForce RTX 3080 Gaming",
                    PCPartCategory.GPU,
                    "PCIe 4.0 x16",
                    320,
                    "Powered by NVIDIA's Ampere architecture with 8704 CUDA cores and 10GB of blazing GDDR6X VRAM. Delivers 4K ray tracing performance. Requires 2x 8-pin PCIe power cables and a 750W+ PSU.",
                    new[] { "PCIe x16 Motherboard Slot", "750W+ Power Supply", "Full-Length Case Clearance (285mm+)" })
            },
            {
                "GeForce RTX 3060 Ti",
                new PartInfoData(
                    "GeForce RTX 3060 Ti",
                    PCPartCategory.GPU,
                    "PCIe 4.0 x16",
                    200,
                    "High-efficiency 1440p gaming powerhouse with 8GB GDDR6 memory, 2nd Gen RT Cores, and DLSS AI upscaling technology. Highly balanced for 600W power supplies.",
                    new[] { "PCIe x16 Motherboard Slot", "600W+ Power Supply", "Standard ATX/mATX Cases" })
            },
            {
                "Radeon RX 580",
                new PartInfoData(
                    "Radeon RX 580 Gaming",
                    PCPartCategory.GPU,
                    "PCIe 3.0 x16",
                    185,
                    "AMD Polaris 20 XTX architecture with 8GB GDDR5 VRAM and 256-bit memory bus. A legendary 1080p gaming card with AMD FreeSync display support.",
                    new[] { "PCIe x16 Slot", "500W+ Power Supply", "Single 8-pin Power Cable" })
            },
            {
                "Radeon RX Vega 64",
                new PartInfoData(
                    "Radeon RX Vega 64",
                    PCPartCategory.GPU,
                    "PCIe 3.0 x16",
                    295,
                    "Flagship Vega architecture featuring 8GB of High Bandwidth Memory (HBM2) stacked directly onto the GPU interposer. High peak power consumption requiring a sturdy 750W+ PSU.",
                    new[] { "PCIe x16 Slot", "750W+ Power Supply", "Dual 8-pin PCIe Connectors" })
            },
            {
                "GeForce GTX 750 Ti",
                new PartInfoData(
                    "GeForce GTX 750 Ti",
                    PCPartCategory.GPU,
                    "PCIe 3.0 x16",
                    60,
                    "Ultra-efficient Maxwell architecture drawing all power directly through the motherboard's PCIe bus without external power cables. Perfect for low-power or budget builds.",
                    new[] { "Any PCIe x16 Slot", "300W+ Power Supply", "Small Form Factor Cases" })
            },
            {
                "Radeon R7 Series",
                new PartInfoData(
                    "Radeon R7 Series",
                    PCPartCategory.GPU,
                    "PCIe 3.0 x8 / x16",
                    30,
                    "Compact low-profile graphics solution with 2GB DDR3 memory, providing multi-monitor display outputs and dedicated video decoding without external power requirements.",
                    new[] { "PCIe x16/x8 Slots", "250W+ Power Supply", "Low-Profile Brackets" })
            },

            // === RAM ===
            {
                "Kingston HyperX FURY DDR4",
                new PartInfoData(
                    "Kingston HyperX FURY DDR4",
                    PCPartCategory.RAM,
                    "DDR4 288-Pin DIMM",
                    15,
                    "High-speed 3200MHz low-profile heat spreader design compatible with Intel XMP and AMD Ryzen memory profiles. Operates at 1.35V with low CAS latency.",
                    new[] { "Any DDR4 Motherboard (B450, B550, Z490, B660)", "Dual-Channel Channel Slots 2 & 4" })
            },
            {
                "Crucial Ballistix DDR4",
                new PartInfoData(
                    "Crucial Ballistix DDR4",
                    PCPartCategory.RAM,
                    "DDR4 288-Pin DIMM",
                    15,
                    "Engineered with Micron E-die chips for exceptional overclocking headroom and 3600MHz CL16 speeds, delivering optimal 1:1 Infinity Fabric ratio on AMD Ryzen processors.",
                    new[] { "AMD B550 / X570 Motherboards", "Intel Z490 / Z590 Motherboards" })
            },

            // === STORAGE ===
            {
                "Gen4 Corsair NVME",
                new PartInfoData(
                    "Gen4 Corsair NVME SSD",
                    PCPartCategory.Storage,
                    "M.2 2280 NVMe (PCIe 4.0 x4)",
                    8,
                    "PCIe Gen4 x4 NVMe technology delivering sequential read speeds up to 7000 MB/s. Mounts directly into the primary M.2 slot linked to the CPU lanes with an aluminum heatsink.",
                    new[] { "PCIe 4.0 M.2 Slots (B550, X570, B660)", "Backwards compatible with PCIe 3.0" })
            },
            {
                "Samsung 970 EVO",
                new PartInfoData(
                    "Samsung 970 EVO 500GB 2280",
                    PCPartCategory.Storage,
                    "M.2 2280 NVMe (PCIe 3.0 x4)",
                    6,
                    "Samsung V-NAND 3-bit MLC and Phoenix controller delivering reliable 3500 MB/s read speeds. Directly powered through motherboard M.2 slot.",
                    new[] { "All M.2 NVMe Motherboards", "PCIe 3.0 & 4.0 compatible" })
            },
            {
                "SSD 1TB 2.5",
                new PartInfoData(
                    "SSD 1TB 2.5\"",
                    PCPartCategory.Storage,
                    "SATA III 6.0 Gb/s",
                    4,
                    "Standard 2.5-inch solid state drive connecting via SATA data cable to the motherboard and SATA 15-pin power cable from the PSU. Offers 560 MB/s transfer speeds.",
                    new[] { "SATA III Ports on Any Motherboard", "Internal 2.5\" Drive Bays" })
            },

            // === PSU ===
            {
                "PSU 500W Standard",
                new PartInfoData(
                    "PSU 500W Standard",
                    PCPartCategory.PSU,
                    "Standard ATX Form Factor",
                    500,
                    "80 Plus Bronze certified power supply delivering 500 watts of continuous power. Ideal for entry to mid-range systems equipped with a 65W CPU and budget to mid-tier GPU.",
                    new[] { "Main ATX 24-Pin", "EPS 4+4 Pin CPU", "PCIe 6+2 Pin GPU", "SATA Connectors" })
            },
            {
                "PSU 1000W Modular",
                new PartInfoData(
                    "PSU 1000W Modular",
                    PCPartCategory.PSU,
                    "Modular ATX Form Factor",
                    1000,
                    "80 Plus Gold certified high-efficiency power unit with fully detachable ribbon cabling. Provides ample overhead for multi-GPU setups or high-TDP cards like the RTX 3080.",
                    new[] { "High-End GPUs (RTX 3080, RX Vega)", "Overclocked CPUs", "Custom Loop Coolers" })
            },

            // === COOLER ===
            {
                "Liquid Cooling Heatsink",
                new PartInfoData(
                    "Liquid Cooling Heatsink (240mm AIO)",
                    PCPartCategory.Cooler,
                    "Universal Bracket (AM4/AM5/LGA)",
                    25,
                    "All-In-One closed loop liquid cooler with a micro-channel copper cold plate, pump block, and 240mm aluminum radiator with twin 120mm PWM fans.",
                    new[] { "AM4 & LGA 115x/1200/1700 Sockets", "Case Radiator Mount (Top/Front)", "4-Pin PWM Pump Header" })
            },
            {
                "AMD Heatsink w/ Fan",
                new PartInfoData(
                    "AMD Wraith Air Cooler with Fan",
                    PCPartCategory.Cooler,
                    "AMD AM4 / AM5 Clip Mechanism",
                    10,
                    "Standard OEM spiral fin air cooler equipped with pre-applied thermal paste and a silent acoustically engineered PWM fan. Directly mounts to motherboard retention clips.",
                    new[] { "AMD AM4 Motherboards", "AMD AM5 Motherboards", "65W TDP Ryzen Processors" })
            }
        };
    }
}
