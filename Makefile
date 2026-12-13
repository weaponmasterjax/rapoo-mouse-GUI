DOTNET := $(shell command -v dotnet 2>/dev/null || echo $(HOME)/.dotnet/dotnet)

.PHONY: test deb msix packages clean

test:
	$(DOTNET) test RapooConfig.sln -c Release

deb:
	./packaging/debian/build-deb.sh

msix:
	./packaging/windows/build-msix.sh

packages: deb msix

clean:
	rm -rf dist build debian/rapoo-legacy-config debian/files debian/.debhelper debian/*.substvars
	$(DOTNET) clean RapooConfig.sln -c Release >/dev/null 2>&1 || true
