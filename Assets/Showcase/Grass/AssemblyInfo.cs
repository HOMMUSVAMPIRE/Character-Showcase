using System.Runtime.CompilerServices;

// The grass's tests shorten how long a camera's blade lists wait before shrinking (GrassField.ShrinkAfter), so
// they needn't wait it out in real time.
[assembly: InternalsVisibleTo("MeridianMotion.Showcase.Tests.Grass")]
