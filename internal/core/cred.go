package core

import (
	"errors"
	"strings"
)

// CredStore stores secrets in the operating system's secure store.
type CredStore interface {
	Set(target, user, secret string) error
	Get(target string) (string, error)
	Delete(target string) error
}

// ErrNoCredential means nothing is stored under the target.
var ErrNoCredential = errors.New("no saved password")

// legacyPrefix is where versions before 1.1.0 (named ShoreDrop) kept saved
// passwords. Reading a site's password falls back to it once and moves the
// secret to the PortHawk name.
const (
	legacyPrefix  = "ShoreDrop/site/"
	currentPrefix = "PortHawk/site/"
)

type migratingStore struct{ CredStore }

func (m migratingStore) Get(target string) (string, error) {
	pw, err := m.CredStore.Get(target)
	if !errors.Is(err, ErrNoCredential) || !strings.HasPrefix(target, currentPrefix) {
		return pw, err
	}
	old := legacyPrefix + strings.TrimPrefix(target, currentPrefix)
	pw, oerr := m.CredStore.Get(old)
	if oerr != nil {
		return "", err
	}
	if m.CredStore.Set(target, "", pw) == nil {
		m.CredStore.Delete(old)
	}
	return pw, nil
}

func (m migratingStore) Delete(target string) error {
	if strings.HasPrefix(target, currentPrefix) {
		m.CredStore.Delete(legacyPrefix + strings.TrimPrefix(target, currentPrefix))
	}
	return m.CredStore.Delete(target)
}

func init() { Credentials = migratingStore{Credentials} }
