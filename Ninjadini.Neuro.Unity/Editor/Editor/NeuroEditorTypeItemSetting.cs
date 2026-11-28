using System;
using System.Collections.Generic;
using System.Text;
using Ninjadini.Neuro.Sync;
using UnityEngine;

namespace Ninjadini.Neuro.Editor
{
    [Serializable]
    public class NeuroEditorTypeItemSetting
    {
        public NeuroEditorGlobalTypeRef Type;
        
        [Tooltip("Customise the name used in type dropdown.\nIn case you want to categorize things like Economy > **, Combat > **, LiveEvents > **\nNOTE: For now, you need to click on the dropdown to see the change")]
        public string DropDownName;
        
        [Tooltip("You can choose to not bake this particular type for builds - perhaps maybe because it is for debug / editor use only.\nNOTE: If you have turned off `BakeDataResourcesForBuild` in Neuro editor settings, it will not be baked even if you have it ticked here.")]
        public bool BakeToResources;
        
        [Tooltip("You can specifically store the JSON data files for this type in a different place from the path set in `PrimaryDataPath` in Neuro editor settings.\n\nThis could be useful for something like localization where you point to specific language version of texts OR maybe prototyping where you point to specific balancing set")]
        public string DataPath;

        [Tooltip("How a new item's RefId is picked for this type. Default follows `RefIdGeneration` in Neuro editor settings.\n\n" +
                 "ForceLowestFree: the lowest free id, filling gaps, so ids stay small - worth it for a type a save holds many of.\n" +
                 "ForceAfterHighest: one past the highest id the type has had, retired ones included and random ones not - small and in the order items were added, never filling a gap.\n" +
                 "ForceRandom: a random 4 char id - worth it for a type several people add to on branches at once, such as texts.")]
        public NeuroRefIdGenerationOverride RefIdGeneration;

        [Tooltip("RefIds that items of this type once had and no longer do - deleted, or moved to another id. A new item never gets one generated, " +
                 "so a save or a hard-coded id still holding it can not silently point at the new item instead.\n\n" +
                 "Neuro adds to this itself. Remove an id by hand only if you know nothing outside the data ever held it. Typing an id into an item's RefId box takes it off the list.\n\n" +
                 "Base36 ids as the data files spell them, separated by spaces.")]
        public string RetiredRefIds;

        public void SetDefaults(Type type)
        {
            Type = new NeuroEditorGlobalTypeRef(){ TypeId = NeuroGlobalTypes.GetTypeIdOrThrow(type, out _) };
            BakeToResources = true;
        }

        /// RetiredRefIds as numbers. Anything that does not parse is left out.
        public List<uint> GetRetiredRefIds()
        {
            var result = new List<uint>();
            if (string.IsNullOrEmpty(RetiredRefIds))
            {
                return result;
            }
            foreach (var part in RetiredRefIds.Split(new[] { ' ', ',', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (NeuroRefId.TryParse(part, out var id) && id > 0)
                {
                    result.Add(id);
                }
            }
            return result;
        }

        /// Adds the id to, or takes it off, RetiredRefIds, which is kept sorted. Returns whether anything changed.
        public bool SetRetired(uint refId, bool retired)
        {
            var ids = GetRetiredRefIds();
            var changed = retired ? !ids.Contains(refId) : ids.Remove(refId);
            if (!changed)
            {
                return false;
            }
            if (retired)
            {
                ids.Add(refId);
            }
            ids.Sort();
            var builder = new StringBuilder();
            foreach (var id in ids)
            {
                if (builder.Length > 0)
                {
                    builder.Append(' ');
                }
                NeuroRefId.Append(builder, id);
            }
            RetiredRefIds = builder.ToString();
            return true;
        }

        public bool IsDefaultValues()
        {
            return string.IsNullOrEmpty(DropDownName) && string.IsNullOrEmpty(DataPath) && BakeToResources
                && RefIdGeneration == NeuroRefIdGenerationOverride.Default
                && string.IsNullOrWhiteSpace(RetiredRefIds);
        }

        public void CopyFrom(NeuroEditorTypeItemSetting other)
        {
            DropDownName = other.DropDownName;
            BakeToResources = other.BakeToResources;
            DataPath = other.DataPath;
            RefIdGeneration = other.RefIdGeneration;
            RetiredRefIds = other.RetiredRefIds;
        }
    }

    /// How NeuroEditorDataProvider.FindNextId() picks a new RefId. See NeuroUnityEditorSettings.RefIdGeneration.
    public enum NeuroRefIdGeneration
    {
        /// A random id in NeuroRefId.GeneratedMinValue..GeneratedMaxValue - always 4 base36 chars, 3 bytes in binary.
        Random,
        /// The lowest id from 1 up that is neither in use nor retired - fills gaps.
        LowestFree,
        /// One past the highest id the type has in use or retired, ids in the random range
        /// (NeuroRefId.GeneratedMinValue up) not counted - never fills a gap, so ids run in the order items were added.
        AfterHighest,
    }

    /// A type's own say over NeuroRefIdGeneration, in NeuroEditorTypeItemSetting.
    public enum NeuroRefIdGenerationOverride
    {
        Default,
        ForceLowestFree,
        ForceRandom,
        ForceAfterHighest,
    }
}
