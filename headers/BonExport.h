#pragma once

// DLL の公開シンボルに付ける修飾子。DLL のビルド時だけ YUMDATANATIVE_EXPORTS を定義する。
#if defined(_WIN32)
#  if defined(BONNATIVE_EXPORTS)
#    define BON_API __declspec(dllexport)
#  else
#    define BON_API __declspec(dllimport)
#  endif
#else
#  define BON_API
#endif
