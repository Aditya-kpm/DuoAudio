using NAudio.CoreAudioApi;

namespace DuoAudio
{
    public class AudioDeviceInfo
    {
        public MMDevice Device { get; }
        public string Name { get; }
        public string Id { get; }
        public bool IsBluetooth { get; }
        public bool IsHandsFree { get; }
        public bool IsStereo { get; }
        public bool IsDefault { get; }

        public AudioDeviceInfo(MMDevice device, bool isDefault)
        {
            Device = device;
            Name = device.FriendlyName;
            Id = device.ID;
            IsDefault = isDefault;

            string lower = Name.ToLowerInvariant();
            IsHandsFree = lower.Contains("hands-free") || lower.Contains("handsfree") || lower.Contains("ag audio");
            IsStereo = lower.Contains("stereo") || (!IsHandsFree && (lower.Contains("headphones") || lower.Contains("speakers")));

            IsBluetooth = lower.Contains("bluetooth") || 
                          lower.Contains("buds") || 
                          lower.Contains("airdopes") || 
                          lower.Contains("wireless") || 
                          lower.Contains("headphone") || 
                          lower.Contains("headset") ||
                          lower.Contains("airpods") ||
                          IsHandsFree;
        }

        public override string ToString()
        {
            string defTag = IsDefault ? " [Default]" : "";
            
            if (IsHandsFree)
            {
                return $"⚠️ [Low Quality Telephony] {Name}{defTag}";
            }
            if (IsStereo || IsBluetooth)
            {
                return $"🎧 [HD Stereo] {Name}{defTag}";
            }
            return $"{Name}{defTag}";
        }
    }
}
