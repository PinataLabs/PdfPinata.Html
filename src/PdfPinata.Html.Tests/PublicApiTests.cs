using System.ComponentModel;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using PeachDrawing.Core;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// The engine can be replaced only while no caller can name one of its types, so nothing a caller
/// sees of this library may be a PeachBrackets or PeachDrawing type.
/// </summary>
public class PublicApiTests
{
    [Test]
    public void No_public_member_exposes_an_engine_type()
    {
        EngineTypeLeaks.In(typeof(HtmlDocumentRenderer).Assembly).Should().BeEmpty();
    }

    [Test]
    [Arguments(typeof(Leaks.AsBaseType))]
    [Arguments(typeof(Leaks.IAsInterface))]
    [Arguments(typeof(Leaks.AsGenericArgumentOfAnInterface))]
    [Arguments(typeof(Leaks.AsAttributeArgument))]
    [Arguments(typeof(Leaks.AsGenericConstraint<>))]
    [Arguments(typeof(Leaks.InANestedType.Nested))]
    [Arguments(typeof(Leaks.InAProtectedNestedType))]
    [Arguments(typeof(Leaks.AsField))]
    [Arguments(typeof(Leaks.AsProperty))]
    [Arguments(typeof(Leaks.AsProtectedProperty))]
    [Arguments(typeof(Leaks.AsParameter))]
    [Arguments(typeof(Leaks.AsConstructorParameter))]
    [Arguments(typeof(Leaks.AsResult))]
    [Arguments(typeof(Leaks.AsGenericArgumentOfAResult))]
    [Arguments(typeof(Leaks.AsArrayElement))]
    [Arguments(typeof(Leaks.AsReferenceParameter))]
    [Arguments(typeof(Leaks.AsEvent))]
    [Arguments(typeof(Leaks.AsMethodConstraint))]
    [Arguments(typeof(Leaks.AsParameterAttributeArgument))]
    public void The_check_sees_an_engine_type_wherever_one_can_show(Type leaking)
    {
        var visibleTypes = leaking.GetNestedTypes(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Prepend(leaking);

        EngineTypeLeaks.Of(visibleTypes).Should().NotBeEmpty();
    }

    [Test]
    public void The_check_passes_over_what_a_caller_cannot_see()
    {
        EngineTypeLeaks.Of([typeof(Leaks.OnlyInside), typeof(Leaks.Hidden)]).Should().BeEmpty();
    }

    /// <summary>One type for each place an engine type can show, and two where it cannot be seen.</summary>
#pragma warning disable CS0067, CS0649, CA1822
    public static class Leaks
    {
        public class AsBaseType : Brush;

        public interface IAsInterface : PeachDrawing.Core.ColorGlyphs.IColorGlyphTarget;

        public abstract class AsGenericArgumentOfAnInterface : IEquatable<PaintColor>
        {
            public abstract bool Equals(PaintColor other);
        }

        [DefaultValue(typeof(Rect), "")]
        public class AsAttributeArgument;

        public class AsGenericConstraint<T> where T : Brush;

        public class InANestedType
        {
            public class Nested
            {
                public Rect Value;
            }
        }

        public class InAProtectedNestedType
        {
            protected class Nested
            {
                public Rect Value;
            }
        }

        public class AsField
        {
            public Rect Value;
        }

        public class AsProperty
        {
            public Rect Value { get; set; }
        }

        public class AsProtectedProperty
        {
            protected Rect Value { get; set; }
        }

        public class AsParameter
        {
            public void Take(Rect value)
            {
            }
        }

        public class AsConstructorParameter
        {
            public AsConstructorParameter(Rect value)
            {
            }
        }

        public class AsResult
        {
            public Rect Give() => default;
        }

        public class AsGenericArgumentOfAResult
        {
            public Task<IReadOnlyList<Rect>> GiveAsync() => Task.FromResult<IReadOnlyList<Rect>>([]);
        }

        public class AsArrayElement
        {
            public Rect[] Give() => [];
        }

        public class AsReferenceParameter
        {
            public void Fill(out Rect value) => value = default;
        }

        public class AsEvent
        {
            public event Action<Rect>? Changed;
        }

        public class AsMethodConstraint
        {
            public void Take<T>(T value) where T : Brush
            {
            }
        }

        public class AsParameterAttributeArgument
        {
            public void Take([DefaultValue(typeof(Rect), "")] int value)
            {
            }
        }

        public class OnlyInside
        {
            private Rect _field;

            internal Rect Inside { get; set; }

            private Rect Give() => _field;

            private class Nested
            {
                public Rect Value;
            }
        }

        internal class Hidden
        {
            public Rect Value;
        }
    }
#pragma warning restore CS0067, CS0649, CA1822
}
