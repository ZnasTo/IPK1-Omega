SHELL := /bin/bash

APP_NAME := ipk-L4-scan
APP_PROJECT := IPK1_Omega/IPK1_Omega/IPK1_Omega.csproj
TEST_PROJECT := IPK1_Omega/IPK1_Omega.Tests/IPK1_Omega.Tests.csproj

PUBLISH_DIR := .publish
RUNTIME := linux-x64
PUBLISH_FLAGS := --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=false

LOGIN := xrecmaa00
ZIP_NAME := $(LOGIN).zip
ZIP_STAGING := .zip-staging


.PHONY: all NixDevShellName restore build test run clean zip

all: build

NixDevShellName:
	@printf '%s\n' csharp

restore:
	dotnet restore $(APP_PROJECT)
	dotnet restore $(TEST_PROJECT)

build: restore
	dotnet publish $(APP_PROJECT) -c Release -r $(RUNTIME) -o $(PUBLISH_DIR) $(PUBLISH_FLAGS)
	cp $(PUBLISH_DIR)/IPK1_Omega ./$(APP_NAME)
	chmod +x ./$(APP_NAME)

test: restore
	dotnet test $(TEST_PROJECT) -c Release --no-restore

run: build
	sudo ./$(APP_NAME) $(ARGS)

clean:
	rm -rf $(PUBLISH_DIR) ./$(APP_NAME)

zip:
	rm -rf $(ZIP_STAGING) $(ZIP_NAME)
	mkdir -p $(ZIP_STAGING)
	cp -a Makefile README.md LICENSE CHANGELOG.md IPK1_Omega $(ZIP_STAGING)/
	find $(ZIP_STAGING) -type d \( -name .git -o -name .idea -o -name .vs -o -name .vscode -o -name bin -o -name obj \) -prune -exec rm -rf {} +
	find $(ZIP_STAGING) -type f \( -name '*.zip' -o -name '*.qcow2' -o -name '*.tar' -o -name '*.tar.gz' -o -name '*.tgz' \) -delete
	rm -rf $(ZIP_STAGING)/result $(ZIP_STAGING)/IPK1_Omega/result
	find $(ZIP_STAGING) -mindepth 1 -type d -name '.*' -prune -exec rm -rf {} +
	cd $(ZIP_STAGING) && zip -r ../$(ZIP_NAME) .
	rm -rf $(ZIP_STAGING)
	@echo "Created $(ZIP_NAME)"