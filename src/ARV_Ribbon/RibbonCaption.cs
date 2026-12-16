using System;
namespace ARV_Ribbon
{
    internal static class RibbonCaption
    {
        internal static void ApplyIcon(object native, System.Windows.Media.ImageSource image)
        {
            if(native==null||image==null)throw new ArgumentNullException(native==null?"native":"image");
            var type=native.GetType();
            // Assign the image on the native parent as well as the public Revit wrapper.
            foreach(var name in new[]{"ImageBinding","LargeImageBinding"})
            {var binding=type.GetProperty(name);if(binding!=null)binding.SetValue(native,null,null);}
            var sync=type.GetProperty("IsSynchronizedWithCurrentItem");if(sync!=null)sync.SetValue(native,false,null);
            foreach(var name in new[]{"Image","LargeImage"})
            {
                var property=type.GetProperty(name);
                if(property==null)throw new MissingMemberException(type.FullName,name);
                property.SetValue(native,image,null);
            }
        }
        internal static void Apply(object native,string text)
        {
            if(native==null)throw new InvalidOperationException("Не найдена кнопка ленты.");
            var type=native.GetType();
            // HideText is an automatic ribbon resize mode, independent of ShowText.
            // Keep these stacked commands at their normal size with readable captions.
            var resize=type.GetProperty("ResizeStyle");
            if(resize==null)throw new MissingMemberException(type.FullName,"ResizeStyle");
            resize.SetValue(native,Enum.Parse(resize.PropertyType,"NoResize"),null);
            var size=type.GetProperty("Size");
            if(size==null)throw new MissingMemberException(type.FullName,"Size");
            size.SetValue(native,Enum.Parse(size.PropertyType,"Standard"),null);
            foreach(var setting in new[]{"ShowText","ShowImage"})
            {
                var property=type.GetProperty(setting);
                if(property==null)throw new MissingMemberException(type.FullName,setting);
                property.SetValue(native,true,null);
            }
            var caption=type.GetProperty("Text");
            if(caption==null)throw new MissingMemberException(type.FullName,"Text");
            caption.SetValue(native,text,null);
        }
    }
}
