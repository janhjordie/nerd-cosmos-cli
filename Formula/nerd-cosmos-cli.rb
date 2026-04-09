class NerdCosmosCli < Formula
  desc "Guided Azure Cosmos DB CLI with interactive discovery and migration planning"
  homepage "https://github.com/janhjordie/nerd-cosmos-cli"
  license "MIT"
  head "https://github.com/janhjordie/nerd-cosmos-cli.git", branch: "main"

  depends_on "azure-cli"
  depends_on "dotnet" => :build

  on_arm do
    resource "azure-cosmos-dmt" do
      url "https://github.com/AzureCosmosDB/data-migration-desktop-tool/releases/download/3.2.0/dmt-3.2.0-mac-arm64.zip"
      sha256 "19abb5bc3e47017e97700af504c6edd3e4fb13c75167ffa3f27f0da4eea61425"
    end
  end

  on_intel do
    resource "azure-cosmos-dmt" do
      url "https://github.com/AzureCosmosDB/data-migration-desktop-tool/releases/download/3.2.0/dmt-3.2.0-mac-x64.zip"
      sha256 "f34a2d6e38e1055808b8577cc405293212dbebfc420603466e981512b2672a70"
    end
  end

  def install
    runtime = Hardware::CPU.arm? ? "osx-arm64" : "osx-x64"

    system "dotnet", "publish", "src/Nerd.Cosmos.Cli/Nerd.Cosmos.Cli.csproj",
           "-c", "Release",
           "-r", runtime,
           "--self-contained", "true",
           "-p:PublishSingleFile=true",
           "-p:PublishTrimmed=false",
           "-o", "publish"

    bin.install "publish/cosmos"

    resource("azure-cosmos-dmt").stage do
      libexec.install Dir["*"]
      bin.install_symlink libexec/"dmt" => "dmt"
    end
  end

  test do
    assert_match "discover", shell_output("#{bin}/cosmos --help")
  end
end