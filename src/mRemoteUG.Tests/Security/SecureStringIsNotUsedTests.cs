using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

using mRemoteUG.App;

using NUnit.Framework;

namespace mRemoteUG.Tests.Security;

/// <summary>
/// ADR-0048: passwords are held as <see cref="string"/>, and <c>System.Security.SecureString</c>
/// is not used anywhere in the application.
/// </summary>
public class SecureStringIsNotUsedTests
{
    [Test]
    public void TheApplicationAssemblyDoesNotReferenceSecureString()
    {
        // Any use of the type - a field, a signature, a local, a `new`, a Marshal helper that
        // takes one - puts a type reference to it in the assembly's metadata.
        using FileStream stream = File.OpenRead(typeof(Runtime).Assembly.Location);
        using var peReader = new PEReader(stream);
        MetadataReader metadata = peReader.GetMetadataReader();

        var references = new List<string>();
        foreach (TypeReferenceHandle handle in metadata.TypeReferences)
        {
            TypeReference reference = metadata.GetTypeReference(handle);
            string ns = metadata.GetString(reference.Namespace);
            string name = metadata.GetString(reference.Name);
            if (ns == "System.Security" && name == "SecureString")
            {
                references.Add($"{ns}.{name}");
            }
        }

        Assert.That(references, Is.Empty);
    }
}
