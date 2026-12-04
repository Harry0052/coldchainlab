.PHONY: install lint test build fetch-data demo-data demo-build demo e2e screenshot coverage

export DEMO_PORT ?= 4173
DEMO_DIR := demo

install:
	dotnet restore ColdChainLab.slnx --locked-mode
	cd $(DEMO_DIR) && npm ci

lint:
	dotnet format ColdChainLab.slnx --verify-no-changes --no-restore

test:
	dotnet test ColdChainLab.slnx --configuration Release --no-restore

coverage:
	scripts/coverage.sh

build:
	dotnet build ColdChainLab.slnx --configuration Release --no-restore

fetch-data:
	scripts/fetch_data.sh

# The demo data file is produced by the real engine from the real trace.
demo-data: build fetch-data
	dotnet run --project src/ColdChainLab.Cli --configuration Release --no-build -- demo-data --out $(DEMO_DIR)/public/data/demo-data.json

demo-build: demo-data
	cd $(DEMO_DIR) && npm ci && npm run build

demo: demo-build
	cd $(DEMO_DIR) && npm run preview

e2e: demo-build
	cd $(DEMO_DIR) && npm run e2e -- --trace off

screenshot: demo-build
	cd $(DEMO_DIR) && npm run screenshot
