using System;
using System.IO;
using Xunit;

namespace Kenma.Tests
{
    public class RuntimeCheckTests
    {
        const string Dir = @"C:\Program Files\dotnet\shared\Microsoft.NETCore.App\10.0.12\";
        const string Regex = "System.Text.RegularExpressions, Version=10.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a";

        static bool Gone(Exception ex) => RuntimeCheck.IsRuntimeGone(ex, Dir, _ => false);
        static bool Present(Exception ex) => RuntimeCheck.IsRuntimeGone(ex, Dir, _ => true);

        [Fact]
        public void A_net_file_missing_from_the_runtime_folder_means_dotnet_was_updated() =>
            Assert.True(Gone(new FileNotFoundException(null, Regex)));

        [Fact]
        public void Found_inside_other_exceptions() =>
            Assert.True(Gone(new InvalidOperationException("outer", new TypeInitializationException("Kenma.PreCheck", new FileLoadException(null, Regex)))));

        [Fact]
        public void Not_when_the_file_is_still_there() =>
            Assert.False(Present(new FileNotFoundException(null, Regex)));

        [Fact]
        public void Not_for_kenmas_own_or_other_files()
        {
            Assert.False(Gone(new FileNotFoundException(null, "Kenma, Version=1.1.0.0, Culture=neutral, PublicKeyToken=null")));
            Assert.False(Gone(new FileNotFoundException(null, "Newtonsoft.Json, Version=13.0.0.0, Culture=neutral, PublicKeyToken=30ad4fe6b2a6aeed")));
            Assert.False(Gone(new FileNotFoundException(null, @"C:\Users\me\history.json")));
            Assert.False(Gone(new FileNotFoundException("no file name")));
            Assert.False(Gone(new InvalidOperationException("unrelated")));
            Assert.False(RuntimeCheck.IsRuntimeGone(null));
        }

        [Fact]
        public void Checks_the_right_file()
        {
            string? asked = null;
            RuntimeCheck.IsRuntimeGone(new FileNotFoundException(null, Regex), Dir, f => { asked = f; return false; });
            Assert.Equal(Path.Combine(Dir, "System.Text.RegularExpressions.dll"), asked);
        }
    }
}
